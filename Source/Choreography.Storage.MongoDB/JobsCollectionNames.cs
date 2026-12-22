// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Names of the job collections for one storage partition.
/// </summary>
internal sealed record JobsCollectionNames
{
    static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    JobsCollectionNames(string suffix)
    {
        Suffix = suffix;
        Jobs = $"{WellKnownCollectionNames.Jobs}{suffix}";
        JobSteps = $"{WellKnownCollectionNames.JobSteps}{suffix}";
        FailedJobSteps = $"{WellKnownCollectionNames.FailedJobSteps}{suffix}";
        JobStepPlans = $"{WellKnownCollectionNames.JobStepPlans}{suffix}";
        JobStepDispatch = $"{WellKnownCollectionNames.JobStepDispatch}{suffix}";
        JobStepEvidence = $"{WellKnownCollectionNames.JobStepEvidence}{suffix}";
    }

    /// <summary>
    /// Gets the unsuffixed collection names.
    /// </summary>
    internal static JobsCollectionNames Default { get; } = new(string.Empty);

    /// <summary>
    /// Gets the suffix identifying the storage partition.
    /// </summary>
    internal string Suffix { get; }

    /// <summary>
    /// Gets the jobs collection name.
    /// </summary>
    internal string Jobs { get; }

    /// <summary>
    /// Gets the active job steps collection name.
    /// </summary>
    internal string JobSteps { get; }

    /// <summary>
    /// Gets the failed job steps collection name.
    /// </summary>
    internal string FailedJobSteps { get; }

    /// <summary>
    /// Gets the job step plans collection name.
    /// </summary>
    internal string JobStepPlans { get; }

    /// <summary>
    /// Gets the job step dispatch collection name.
    /// </summary>
    internal string JobStepDispatch { get; }

    /// <summary>
    /// Gets the job step success evidence collection name.
    /// </summary>
    internal string JobStepEvidence { get; }

    /// <summary>
    /// Gets the collection names for the given scope and namespace.
    /// </summary>
    /// <remarks>
    /// This is a persisted contract: write scope, then namespace, each as a signed 32-bit big-endian UTF-8
    /// byte count (-1 for null), followed by the UTF-8 bytes. The suffix is a hyphen and the first 16 bytes
    /// of the SHA-256 digest as lowercase hexadecimal.
    /// </remarks>
    /// <param name="scope">The storage scope.</param>
    /// <param name="namespace">The effective namespace.</param>
    /// <returns>The names of the collections for the pair.</returns>
    internal static JobsCollectionNames For(string? scope, string? @namespace)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(hash, scope);
        Append(hash, @namespace);
        Span<byte> digest = stackalloc byte[32];
        hash.GetHashAndReset(digest);
        return new($"-{Convert.ToHexStringLower(digest[..16])}");
    }

    static void Append(IncrementalHash hash, string? part)
    {
        Span<byte> length = stackalloc byte[sizeof(int)];
        var bytes = part is null ? null : _utf8.GetBytes(part);
        BinaryPrimitives.WriteInt32BigEndian(length, bytes?.Length ?? -1);
        hash.AppendData(length);
        if (bytes is not null)
        {
            hash.AppendData(bytes);
        }
    }
}
