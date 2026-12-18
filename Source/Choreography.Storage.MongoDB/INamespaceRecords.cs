// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Stores the namespaces that use a jobs database.
/// </summary>
internal interface INamespaceRecords
{
    /// <summary>
    /// Reads all namespaces using the database.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The recorded namespaces.</returns>
    Task<IReadOnlyList<NamespaceRecord>> ReadAll(CancellationToken cancellationToken);

    /// <summary>
    /// Checks whether the database already holds any jobs.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether there are any jobs in the database.</returns>
    Task<bool> HoldsJobs(CancellationToken cancellationToken);

    /// <summary>
    /// Records a namespace if it is not already recorded.
    /// </summary>
    /// <param name="record">The namespace to record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the namespace is recorded.</returns>
    Task Record(NamespaceRecord record, CancellationToken cancellationToken);
}
