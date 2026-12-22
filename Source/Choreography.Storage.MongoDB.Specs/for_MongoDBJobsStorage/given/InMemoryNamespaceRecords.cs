// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.given;

internal sealed class InMemoryNamespaceRecords(IReadOnlyList<NamespaceRecord> existingRecords, bool holdsJobs, bool holdsSeparateJobs)
{
    readonly ConcurrentDictionary<string, List<NamespaceRecord>> _databases = new(DatabaseNameComparer.Instance);
    readonly ConcurrentDictionary<string, DatabaseOwner> _owners = new(DatabaseNameComparer.Instance);
    readonly IReadOnlyList<NamespaceRecord> _existingRecords = existingRecords;

    public string? RefusedSpelling { get; set; }

    /// <summary>
    /// Gets or sets whether reads miss every write, as for a process that read before another process wrote.
    /// </summary>
    public bool ReadsMissWrites { get; set; }

    public INamespaceRecords For(string database) =>
        new Records(database, this, _databases.GetOrAdd(database, static (_, seed) => [.. seed], _existingRecords));

    public DatabaseOwner? OwnerOf(string database) => _owners.TryGetValue(database, out var owner) ? owner : null;

    bool CollectionHoldsJobs(string collection) => collection == WellKnownCollectionNames.Jobs ? holdsJobs : holdsSeparateJobs;

    sealed class Records(string database, InMemoryNamespaceRecords owner, List<NamespaceRecord> records) : INamespaceRecords
    {
        public Task<IReadOnlyList<NamespaceRecord>> ReadAll(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<NamespaceRecord>>(owner.ReadsMissWrites ? [.. owner._existingRecords] : [.. records]);

        public Task<bool> HoldsJobs(string collection, CancellationToken cancellationToken) => Task.FromResult(owner.CollectionHoldsJobs(collection));

        public Task Record(NamespaceRecord record, CancellationToken cancellationToken)
        {
            RefuseOtherSpelling();
            if (!records.Exists(existing => (existing.Scope, existing.Namespace) == (record.Scope, record.Namespace)))
            {
                records.Add(record);
            }
            return Task.CompletedTask;
        }

        public Task<DatabaseOwner?> ReadOwner(CancellationToken cancellationToken) =>
            Task.FromResult(owner.ReadsMissWrites ? null : owner.OwnerOf(database));

        public Task<DatabaseOwner> ClaimOwner(DatabaseOwner candidate, CancellationToken cancellationToken)
        {
            RefuseOtherSpelling();
            return Task.FromResult(owner._owners.GetOrAdd(database, candidate));
        }

        void RefuseOtherSpelling()
        {
            if (string.Equals(database, owner.RefusedSpelling, StringComparison.Ordinal))
            {
                throw new DatabaseSpelledDifferently(database, new MongoException("db already exists with different case"));
            }
        }
    }
}
