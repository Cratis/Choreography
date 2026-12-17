// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.MongoDB.Serialization;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.given;

public class a_jobs_storage : Specification
{
    protected IMongoClient _client;
    protected RecordingLogger _logger;
    protected MongoDBJobsStorage _storage;

    protected virtual IReadOnlyList<string> ExistingDatabases => ["admin"];

    protected virtual Func<string, string, string>? Resolver => null;

    void Establish()
    {
        _client = Substitute.For<IMongoClient>();
        _client.ListDatabaseNames(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            var cursor = Substitute.For<IAsyncCursor<string>>();
            cursor.MoveNext(Arg.Any<CancellationToken>()).Returns(true, false);
            cursor.Current.Returns(ExistingDatabases);
            return cursor;
        });
        _logger = new RecordingLogger();
        _storage = new(
            _client,
            Substitute.For<IJobTypes>(),
            Substitute.For<ICustomSerializers>(),
            Options.Create(new MongoDBJobsStorageOptions { DatabaseNameResolver = Resolver }),
            _logger);
    }
}
