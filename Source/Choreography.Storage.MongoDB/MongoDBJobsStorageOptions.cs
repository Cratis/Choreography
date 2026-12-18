// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Represents the options for <see cref="MongoDBJobsStorage"/>.
/// </summary>
public class MongoDBJobsStorageOptions
{
    /// <summary>
    /// Gets the function that resolves the database name for a scope and namespace.
    /// </summary>
    /// <remarks>
    /// When not set, <see cref="DatabaseNames.ForJobs"/> decides. Provide a resolver to match an existing
    /// naming scheme — Chronicle, for instance, maps its event store and namespace onto the same names its own
    /// storage has always used, so existing job data stays where it is. Names that differ only by case
    /// are the same MongoDB database.
    /// </remarks>
    public Func<string, string, string>? DatabaseNameResolver { get; set; }

    /// <summary>
    /// Gets the names of jobs databases that are known to hold the jobs of more than one tenant.
    /// </summary>
    /// <remarks>
    /// Applies only when the host registers <c>ITenancy</c>. Each jobs database has one owning namespace, and a
    /// namespace of another tenant is refused with <see cref="NamespaceCollisionRefused"/>. A database listed here
    /// keeps serving every namespace that reaches it and logs an error for each other tenant, so jobs written before
    /// the owner was recorded are not stranded. Names are compared ignoring case, as MongoDB does.
    /// </remarks>
    public IList<string> SharedDatabases { get; } = [];

    /// <summary>
    /// Gets or sets how many times a storage operation is retried after failing with a transient error
    /// (wait queue full, timeout, connection failure). Defaults to 5; zero disables retrying.
    /// </summary>
    public int TransientRetryCount { get; set; } = 5;

    /// <summary>
    /// Gets or sets the delay before the first retry of a transient failure. It doubles for every
    /// following retry and is randomized to avoid synchronized retries. Defaults to 200 milliseconds.
    /// </summary>
    public TimeSpan TransientRetryBaseDelay { get; set; } = TimeSpan.FromMilliseconds(200);
}
