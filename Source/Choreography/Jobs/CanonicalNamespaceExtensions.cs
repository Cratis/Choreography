// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Cratis.Choreography.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Resolves the namespace spelling used for jobs grain identities.
/// </summary>
internal static class CanonicalNamespaceExtensions
{
    /// <summary>
    /// Resolves jobs storage asynchronously when the implementation supports it.
    /// </summary>
    /// <param name="storage">The jobs storage.</param>
    /// <param name="scope">The storage scope.</param>
    /// <param name="namespace">The requested namespace.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The storage for the scope and namespace.</returns>
    internal static ValueTask<JobsStorage> ResolveAsync(this IJobsStorage storage, string scope, string @namespace, CancellationToken cancellationToken = default) =>
        storage is IAsyncJobsStorage asyncStorage
            ? asyncStorage.GetForAsync(scope, @namespace, cancellationToken)
            : new(storage.GetFor(scope, @namespace));

    /// <summary>
    /// Gets the storage-provided spelling when available.
    /// </summary>
    /// <param name="storage">The jobs storage.</param>
    /// <param name="services">The host services containing any tenant resolver.</param>
    /// <param name="scope">The storage scope.</param>
    /// <param name="namespace">The requested namespace.</param>
    /// <returns>The stored spelling if it names the same tenant, or the requested namespace.</returns>
    internal static string CanonicalNamespaceFor(this IJobsStorage storage, IServiceProvider services, string scope, string @namespace)
    {
        if (string.IsNullOrEmpty(scope) || string.IsNullOrEmpty(@namespace) || storage is not ICanonicalNamespaces namespaces)
        {
            return @namespace;
        }

        var canonical = namespaces.GetCanonicalNamespace(scope, @namespace);
        if (string.Equals(canonical, @namespace, StringComparison.Ordinal))
        {
            return @namespace;
        }

        var tenancy = services.GetService<ITenancy>();
        return tenancy is null || string.Equals(tenancy.TenantFor(scope, @namespace), tenancy.TenantFor(scope, canonical), StringComparison.Ordinal)
            ? canonical
            : @namespace;
    }

    /// <summary>
    /// Gets the job key under the stored spelling of its namespace.
    /// </summary>
    /// <param name="storage">The jobs storage.</param>
    /// <param name="services">The host services containing any tenant resolver.</param>
    /// <param name="key">The requested job key.</param>
    /// <returns>The job key with the stored namespace spelling when available.</returns>
    internal static JobKey Canonical(this IJobsStorage storage, IServiceProvider services, JobKey key) =>
        key with { Namespace = storage.CanonicalNamespaceFor(services, key.Scope, key.Namespace) };
}
