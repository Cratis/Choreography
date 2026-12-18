// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.given;

internal sealed class InMemoryNamespaceRecords(IReadOnlyList<NamespaceRecord> existingRecords, bool holdsJobs)
{
    readonly ConcurrentDictionary<string, List<NamespaceRecord>> _databases = new(DatabaseNameComparer.Instance);

    public string? RefusedSpelling { get; set; }

    public INamespaceRecords For(string database) =>
        new Records(database, this, _databases.GetOrAdd(database, static (_, seed) => [.. seed], existingRecords), holdsJobs);

    sealed class Records(string database, InMemoryNamespaceRecords owner, List<NamespaceRecord> records, bool holdsJobs) : INamespaceRecords
    {
        public Task<IReadOnlyList<NamespaceRecord>> ReadAll(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<NamespaceRecord>>([.. records]);

        public Task<bool> HoldsJobs(CancellationToken cancellationToken) => Task.FromResult(holdsJobs);

        public Task Record(NamespaceRecord record, CancellationToken cancellationToken)
        {
            if (string.Equals(database, owner.RefusedSpelling, StringComparison.Ordinal))
            {
                throw new DatabaseSpelledDifferently(database, new MongoException("db already exists with different case"));
            }
            if (!records.Exists(existing => (existing.Scope, existing.Namespace) == (record.Scope, record.Namespace)))
            {
                records.Add(record);
            }
            return Task.CompletedTask;
        }
    }
}
