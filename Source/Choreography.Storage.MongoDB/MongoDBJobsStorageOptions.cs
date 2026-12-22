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
    /// Gets the names of jobs databases that isolate each scope and namespace in separate collections.
    /// </summary>
    /// <remarks>
    /// Applies with or without ITenancy. When the host registers ITenancy, a namespace of another tenant is
    /// refused with <see cref="NamespaceCollisionRefused"/> unless the database is listed here. Names are compared
    /// ignoring case, as MongoDB does.
    /// </remarks>
    public IList<string> SharedDatabases { get; } = [];

    /// <summary>
    /// Gets the one namespace per shared database that keeps using its default collections, by database name.
    /// </summary>
    /// <remarks>
    /// Defaults to empty. Unassigned legacy jobs are kept but not run. Database names are compared ignoring case,
    /// as MongoDB does. Entries for databases not listed in <see cref="SharedDatabases"/> have no effect.
    /// </remarks>
    public IDictionary<string, LegacyJobsOwner> LegacyJobsOwners { get; } = new Dictionary<string, LegacyJobsOwner>(DatabaseNameComparer.Instance);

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
