// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Cratis.Choreography.Json;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Represents the result of performing a job step.
/// </summary>
/// <param name="result">The result.</param>
[GenerateSerializer]
public class JobStepResult(Result<object, PerformJobStepError> result)
{
    [Id(0)]
    readonly Result<object, PerformJobStepError> _result = result;

    /// <summary>
    /// Creates a succeeded <see cref="JobStepResult"/>.
    /// </summary>
    /// <param name="input">The optional result object.</param>
    /// <returns>The <see cref="JobStepResult"/>.</returns>
    public static JobStepResult Succeeded(object? input = default) => new(Result.Success<object, PerformJobStepError>(input ?? string.Empty));

    /// <summary>
    /// Creates a failed <see cref="JobStepResult"/>.
    /// </summary>
    /// <param name="input">The error messages.</param>
    /// <returns>The <see cref="JobStepResult"/>.</returns>
    public static JobStepResult Failed(PerformJobStepError input) => new(Result<object, PerformJobStepError>.Failed(input));

    /// <summary>
    /// Creates a failed <see cref="JobStepResult"/>.
    /// </summary>
    /// <param name="messages">The error messages.</param>
    /// <returns>The <see cref="JobStepResult"/>.</returns>
    public static JobStepResult Failed(params string[] messages) => new(PerformJobStepError.Failed(messages, string.Empty));

    /// <summary>
    /// Try to get the full result, if not it tries to get the partial result.
    /// </summary>
    /// <param name="result">The optional full or partial result.</param>
    /// <param name="error">The optional <see cref="PerformJobStepError"/> error when the result was partial or fully failed.</param>
    /// <param name="jsonSerializerOptions">The <see cref="JsonSerializerOptions"/> to use for deserialization.</param>
    /// <typeparam name="TResult">The type of the result.</typeparam>
    /// <returns>True if full result, false if partial or none result.</returns>
    public bool TryGetFullResult<TResult>([NotNullWhen(true)] out TResult result, [NotNullWhen(false)] out PerformJobStepError error, JsonSerializerOptions jsonSerializerOptions)
        where TResult : class
    {
        error = null!;
        if (_result.TryGetResult(out var fullResult))
        {
            result = fullResult.DeserializeIfNecessary<TResult>(jsonSerializerOptions)!;
            return true;
        }

        error = _result.AsT1;
        result = error.PartialResult?.DeserializeIfNecessary<TResult>(jsonSerializerOptions) ?? null!;
        return false;
    }

    /// <summary>
    /// Try to get the error.
    /// </summary>
    /// <param name="error">The optional error.</param>
    /// <returns>True if error, false if not.</returns>
    public bool TryGetError([NotNullWhen(true)] out PerformJobStepError error) => _result.TryGetError(out error);

    /// <summary>
    /// Restores a terminal result from the dispatch journal.
    /// </summary>
    /// <param name="outcome">The recorded dispatch outcome.</param>
    /// <param name="result">The recorded result, when present.</param>
    /// <param name="options">The options used to deserialize the result.</param>
    /// <returns>The result of the journaled step attempt.</returns>
    internal static JobStepResult RestoreFromDispatch(JobStepDispatchOutcome outcome, string? result, JsonSerializerOptions options)
    {
        if (outcome == JobStepDispatchOutcome.ResultTooLarge)
        {
            return DispatchResultTooLarge();
        }

        var succeeded = outcome == JobStepDispatchOutcome.Succeeded;
        if (result is null)
        {
            return succeeded ? Succeeded() : Failed();
        }

        return succeeded
            ? Succeeded(JsonSerializer.Deserialize<object>(result, options))
            : Failed(JsonSerializer.Deserialize<PerformJobStepError>(result, options)!);
    }

    /// <summary>
    /// Creates the failure for a result that could not fit in the dispatch journal.
    /// </summary>
    /// <returns>The terminal failure without the rejected payload.</returns>
    internal static JobStepResult DispatchResultTooLarge() => Failed("Job step result exceeds the dispatch journal storage limit.");

    /// <summary>
    /// Serializes the success or failure result for the dispatch journal.
    /// </summary>
    /// <param name="options">The options used to serialize the result.</param>
    /// <returns>The serialized result.</returns>
    internal string SerializeForDispatch(JsonSerializerOptions options) => _result.TryGetResult(out var value)
        ? JsonSerializer.Serialize(value, options)
        : JsonSerializer.Serialize(_result.AsT1, options);
}
