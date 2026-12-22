// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.MongoDB.Serialization;
using Cratis.Choreography.Tenancy;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.given;

public class a_jobs_storage : Specification
{
    protected IMongoClient _client;
    protected RecordingLogger _logger;
    protected MongoDBJobsStorage _storage;

    private protected InMemoryNamespaceRecords _namespaceRecords;

    protected virtual IReadOnlyList<string> ExistingDatabases => ["admin"];

    protected virtual Func<string, string, string>? Resolver => null;

    protected virtual ITenancy? Tenancy => null;

    protected virtual bool HoldsJobs => false;

    protected virtual bool HoldsSeparateJobs => false;

    private protected virtual IReadOnlyList<NamespaceRecord> ExistingRecords => [];

    protected virtual IReadOnlyList<string> SharedDatabases => [];

    protected virtual bool SeparateNamespaces => false;

    protected virtual IReadOnlyDictionary<string, LegacyJobsOwner> LegacyJobsOwners => new Dictionary<string, LegacyJobsOwner>(StringComparer.Ordinal);

    IServiceProvider _services;

    void Establish()
    {
        _client = Substitute.For<IMongoClient>();
        _client.Cluster.Returns(Substitute.For<ICluster>());
        _client.ListDatabaseNames(Arg.Any<CancellationToken>()).Returns(_ => DatabaseNamesCursor());
        _client.ListDatabaseNamesAsync(Arg.Any<CancellationToken>()).Returns(_ => DatabaseNamesCursor());
        _client.GetDatabase(Arg.Any<string>(), Arg.Any<MongoDatabaseSettings>()).Returns(call =>
        {
            var database = Substitute.For<IMongoDatabase>();
            database.DatabaseNamespace.Returns(new DatabaseNamespace(call.ArgAt<string>(0)));
            return database;
        });

        // Evaluate first: an override that configures its own substitute must not run inside Returns().
        var tenancy = Tenancy;
        _services = Substitute.For<IServiceProvider>();
        _services.GetService(typeof(ITenancy)).Returns(tenancy);
        _namespaceRecords = new(ExistingRecords, HoldsJobs, HoldsSeparateJobs);
        _logger = new RecordingLogger();
        _storage = AnotherSilo();
    }

    /// <summary>
    /// Creates a storage with its own caches over the same databases, as another process would.
    /// </summary>
    /// <returns>The new storage.</returns>
    protected MongoDBJobsStorage AnotherSilo()
    {
        var options = new MongoDBJobsStorageOptions
        {
            DatabaseNameResolver = Resolver,
            SeparateNamespacesInSharedDatabases = SeparateNamespaces
        };
        foreach (var database in SharedDatabases)
        {
            options.SharedDatabases.Add(database);
        }
        foreach (var (database, owner) in LegacyJobsOwners)
        {
            options.LegacyJobsOwners.Add(database, owner);
        }

        return new(
            _client,
            Substitute.For<IJobTypes>(),
            Substitute.For<ICustomSerializers>(),
            Options.Create(options),
            _logger,
            _services)
        {
            NamespaceRecordsFor = database => _namespaceRecords.For(database.DatabaseNamespace.DatabaseName)
        };
    }

    protected IAsyncCursor<string> DatabaseNamesCursor()
    {
        var cursor = Substitute.For<IAsyncCursor<string>>();
        cursor.MoveNext(Arg.Any<CancellationToken>()).Returns(true, false);
        cursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(true, false);
        cursor.Current.Returns(ExistingDatabases);
        return cursor;
    }
}
