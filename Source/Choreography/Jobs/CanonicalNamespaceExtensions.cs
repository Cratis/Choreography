// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Resolves the namespace spelling used for jobs grain identities.
/// </summary>
internal static class CanonicalNamespaceExtensions
{
    /// <summary>
    /// Gets the storage-provided spelling when available.
    /// </summary>
    /// <param name="storage">The jobs storage.</param>
    /// <param name="scope">The storage scope.</param>
    /// <param name="namespace">The requested namespace.</param>
    /// <returns>The stored spelling, or the requested namespace.</returns>
    internal static string CanonicalNamespaceFor(this IJobsStorage storage, string scope, string @namespace) =>
        storage is ICanonicalNamespaces namespaces ? namespaces.GetCanonicalNamespace(scope, @namespace) : @namespace;

    /// <summary>
    /// Gets the job key under the stored spelling of its namespace.
    /// </summary>
    /// <param name="storage">The jobs storage.</param>
    /// <param name="key">The requested job key.</param>
    /// <returns>The job key with the stored namespace spelling when available.</returns>
    internal static JobKey Canonical(this IJobsStorage storage, JobKey key) =>
        key with { Namespace = storage.CanonicalNamespaceFor(key.Scope, key.Namespace) };
}
