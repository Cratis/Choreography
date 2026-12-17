// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.MongoDB.Serialization;
using Cratis.Choreography.Tenancy;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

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

    private protected virtual IReadOnlyList<NamespaceRecord> ExistingRecords => [];

    void Establish()
    {
        _client = Substitute.For<IMongoClient>();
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
        var services = Substitute.For<IServiceProvider>();
        services.GetService(typeof(ITenancy)).Returns(tenancy);
        _namespaceRecords = new(ExistingRecords, HoldsJobs);
        _logger = new RecordingLogger();
        _storage = new(
            _client,
            Substitute.For<IJobTypes>(),
            Substitute.For<ICustomSerializers>(),
            Options.Create(new MongoDBJobsStorageOptions { DatabaseNameResolver = Resolver }),
            _logger,
            services)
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
