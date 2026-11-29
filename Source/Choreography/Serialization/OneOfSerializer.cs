// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Cratis.Monads;
using OneOf;
using Orleans.Serialization;
using Orleans.Serialization.Buffers;
using Orleans.Serialization.Cloning;
using Orleans.Serialization.Codecs;
using Orleans.Serialization.Serializers;
using Orleans.Serialization.WireProtocol;
using None = OneOf.Types.None;

namespace Cratis.Choreography.Serialization;

/// <summary>
/// Represents a serializer for Cratis monads, <see cref="OneOf"/> types, and <c language="csharp">OneOfBase</c> derivatives.
/// </summary>
/// <remarks>
/// A single generalized codec serves these types, so the read path receives no expected-type context.
/// The wire format is therefore self-describing: the concrete type (field 0), the active case index
/// (field 1) and the active value (field 2). The active value is written by its own codec, so concepts and
/// other custom types nested inside a monad or OneOf round-trip correctly across silos. This path is only exercised
/// on cross-silo grain calls — local calls deep-copy the instance directly.
/// </remarks>
public class OneOfSerializer : IGeneralizedCodec, IGeneralizedCopier, ITypeFilter
{
    static readonly Type _codecType = typeof(OneOfSerializer);

    /// <inheritdoc/>
    public object? DeepCopy(object? input, CopyContext context) => input;

    /// <inheritdoc/>
    public bool IsSupportedType(Type type) => IsSupported(type);

    /// <inheritdoc/>
    /// <remarks>
    /// A closed generic type is left undecided even when this serializer handles it, so Orleans checks its
    /// generic arguments; see <see cref="ClosedGenericTypes"/>.
    /// </remarks>
    public bool? IsTypeAllowed(Type type) => !type.IsClosedGeneric() && IsSupported(type) ? true : null;

    /// <inheritdoc/>
    public object ReadValue<TInput>(ref Reader<TInput> reader, Field field)
    {
        if (field.WireType == WireType.Reference)
        {
            return ReferenceCodec.ReadReference<object, TInput>(ref reader, field)!;
        }

        field.EnsureWireTypeTagDelimited();
        var placeholderReferenceId = ReferenceCodec.CreateRecordPlaceholder(reader.Session);

        Type? oneOfType = null;
        var index = 0;
        object? value = null;
        var fieldId = 0u;

        while (true)
        {
            var header = reader.ReadFieldHeader();

            if (header.IsEndBaseOrEndObject)
            {
                break;
            }

            fieldId += header.FieldIdDelta;
            switch (fieldId)
            {
                case 0:
                    oneOfType = TypeSerializerCodec.ReadValue(ref reader, header);
                    break;
                case 1:
                    index = Int32Codec.ReadValue(ref reader, header);
                    break;
                case 2:
                    value = ObjectCodec.ReadValue(ref reader, header);
                    break;
                default:
                    reader.ConsumeUnknownField(header);
                    break;
            }
        }

        var result = ReconstructValue(oneOfType, index, value);
        ReferenceCodec.RecordObject(reader.Session, result, placeholderReferenceId);
        return result;
    }

    /// <inheritdoc/>
    public void WriteField<TBufferWriter>(ref Writer<TBufferWriter> writer, uint fieldIdDelta, [AllowNull] Type expectedType, [AllowNull] object? value)
        where TBufferWriter : IBufferWriter<byte>
    {
        if (ReferenceCodec.TryWriteReferenceField(ref writer, fieldIdDelta, expectedType, value))
        {
            return;
        }

        var type = value.GetType();
        var (index, payload) = MonadTypes.IsMonad(type)
            ? GetMonadCase(type, (IMonadValue)value)
            : GetOneOfCase((IOneOf)value);

        writer.WriteFieldHeader(fieldIdDelta, expectedType, _codecType, WireType.TagDelimited);
        TypeSerializerCodec.WriteField(ref writer, 0, type);
        Int32Codec.WriteField(ref writer, 1, index);
        ObjectCodec.WriteField(ref writer, 1, payload);
        writer.WriteEndObject();
    }

    static (int Index, object? Payload) GetMonadCase(Type type, IMonadValue monad) =>
        (monad.CaseIndex, IsSyntheticEmptyCase(type, monad.CaseIndex) ? default(None) : monad.Value);

    static (int Index, object? Payload) GetOneOfCase(IOneOf oneOf) => (oneOf.Index, oneOf.Value);

    static object ReconstructValue(Type? type, int index, object? payload) =>
        type is not null && MonadTypes.IsMonad(type)
            ? ReconstructMonad(type, index, payload)
            : Reconstruct(type!, index, payload!);

    static object ReconstructMonad(Type type, int index, object? payload)
    {
        var caseType = MonadTypes.GetCaseTypes(type)[index];

        // The wire always carries OneOf.None for a synthetic empty case; the installed Fundamentals supplies its local empty case type.
        payload = IsSyntheticEmptyCase(type, index) ? Activator.CreateInstance(caseType) : ConvertToCaseType(payload, caseType);

        return MonadTypes.Create(type, index, payload);
    }

    /// <summary>
    /// Converts a decoded payload to the case type the way reflection binding does for the OneOf path.
    /// </summary>
    /// <remarks>
    /// The untyped object codec decodes an enum without a generated codec as its underlying integral value.
    /// The OneOf path accepted that through reflection binding; the monad factory checks the type strictly.
    /// </remarks>
    /// <param name="payload">The decoded payload.</param>
    /// <param name="caseType">The type of the active case.</param>
    /// <returns>The payload as an instance of the case type, or the payload unchanged when no conversion applies.</returns>
    static object? ConvertToCaseType(object? payload, Type caseType)
    {
        if (payload is null || caseType.IsInstanceOfType(payload))
        {
            return payload;
        }

        var targetType = Nullable.GetUnderlyingType(caseType) ?? caseType;
        if (targetType.IsEnum && payload.GetType().IsPrimitive)
        {
            return Enum.ToObject(targetType, payload);
        }

        if (targetType.IsPrimitive && (payload.GetType().IsPrimitive || payload.GetType().IsEnum))
        {
            return Convert.ChangeType(payload, targetType, System.Globalization.CultureInfo.InvariantCulture);
        }

        return payload;
    }

    static bool IsSyntheticEmptyCase(Type type, int index)
    {
        // An application can also pass None as a type argument. Only the monad's own empty arms are synthetic.
        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        return index switch
        {
            0 => definition == typeof(Result<>) || definition == typeof(Catch),
            1 => definition == typeof(Option<>),
            _ => false
        };
    }

    /// <summary>
    /// Reconstructs a OneOf (or OneOfBase derivative) instance from its concrete type, active case index and value.
    /// </summary>
    /// <param name="oneOfType">The concrete OneOf type that was serialized.</param>
    /// <param name="index">The active case index.</param>
    /// <param name="value">The active value.</param>
    /// <returns>The reconstructed instance.</returns>
    /// <exception cref="CannotReconstructOneOf">Thrown when the type cannot be reconstructed.</exception>
    static object Reconstruct(Type oneOfType, int index, object value)
    {
        var oneOfBaseType = GetOneOfTypeWithCases(oneOfType);
        var caseTypes = oneOfBaseType.GetGenericArguments();
        var oneOfStructType = Type.GetType($"OneOf.OneOf`{caseTypes.Length}, OneOf")!.MakeGenericType(caseTypes);
        var fromMethod = oneOfStructType.GetMethod($"FromT{index}", BindingFlags.Public | BindingFlags.Static)!;
        var oneOfStruct = fromMethod.Invoke(null, [value]);

        if (oneOfType == oneOfStructType)
        {
            return oneOfStruct!;
        }

        // A OneOfBase derivative — invoke the constructor that takes the OneOf<...> struct.
        var constructor = oneOfType.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null,
            [oneOfStructType],
            modifiers: null)
            ?? throw new CannotReconstructOneOf(oneOfType);

        return constructor.Invoke([oneOfStruct]);
    }

    /// <summary>
    /// Gets the type that carries the OneOf case type arguments — either the OneOf struct itself or the
    /// <c language="csharp">OneOfBase&lt;...&gt;</c> base of a derivative.
    /// </summary>
    /// <param name="type">The concrete type.</param>
    /// <returns>The generic type carrying the case type arguments.</returns>
    /// <exception cref="CannotReconstructOneOf">Thrown when the type is not a OneOf or OneOfBase derivative.</exception>
    static Type GetOneOfTypeWithCases(Type type)
    {
        if (type.IsGenericType && type.Namespace == typeof(OneOf<,>).Namespace && type.Name.StartsWith("OneOf`", StringComparison.Ordinal))
        {
            return type;
        }

        return TypeAndBaseTypes(type).FirstOrDefault(IsOneOfBaseWithCases) ?? throw new CannotReconstructOneOf(type);
    }

    static bool IsSupported(Type type) =>
        type == _codecType ||
        MonadTypes.IsMonad(type) ||
        type.Namespace?.Equals(typeof(OneOf<,>).Namespace) == true ||
        TypeAndBaseTypes(type).Any(IsOneOfBase);

    static bool IsOneOfBaseWithCases(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition().Name.StartsWith("OneOfBase`", StringComparison.Ordinal);

    static bool IsOneOfBase(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition().Name.Contains("OneOfBase");

    static IEnumerable<Type> TypeAndBaseTypes(Type type)
    {
        for (var current = type; current != typeof(object) && current is not null; current = current.BaseType)
        {
            yield return current;
        }
    }
}
