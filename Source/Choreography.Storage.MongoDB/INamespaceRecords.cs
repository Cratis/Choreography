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
    /// Checks whether a jobs collection already holds any jobs.
    /// </summary>
    /// <param name="collection">The jobs collection to check.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether there are any jobs in the collection.</returns>
    Task<bool> HoldsJobs(string collection, CancellationToken cancellationToken);

    /// <summary>
    /// Records a namespace if it is not already recorded.
    /// </summary>
    /// <param name="record">The namespace to record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the namespace is recorded.</returns>
    Task Record(NamespaceRecord record, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the owner of the database.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The owner, or <see langword="null"/> when no owner is recorded yet.</returns>
    Task<DatabaseOwner?> ReadOwner(CancellationToken cancellationToken);

    /// <summary>
    /// Records the owner of the database unless one is already recorded. The first write across all processes wins.
    /// </summary>
    /// <param name="candidate">The owner to record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The recorded owner: the candidate, or the owner another claim recorded first.</returns>
    Task<DatabaseOwner> ClaimOwner(DatabaseOwner candidate, CancellationToken cancellationToken);
}
