// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage;

public class and_database_name_lookup_recovers : given.a_jobs_storage
{
    void Establish()
    {
        var cursor = Substitute.For<IAsyncCursor<string>>();
        cursor.MoveNext(Arg.Any<CancellationToken>()).Returns(true, false);
        cursor.Current.Returns(["app+jobs+Hive-Consulting"]);
        _client.ListDatabaseNames(Arg.Any<CancellationToken>()).Returns(
            _ => throw new MongoException("Database name lookup failed"),
            _ => cursor);

        _storage.GetFor("app", "hive-consulting");
    }

    void Because() => _storage.GetFor("app", "hive-consulting");

    [Fact] void should_open_the_requested_spelling_when_lookup_fails() => _client.Received(1).GetDatabase("app+jobs+hive-consulting", Arg.Any<MongoDatabaseSettings>());
    [Fact] void should_open_the_confirmed_spelling_after_lookup_recovers() => _client.Received(1).GetDatabase("app+jobs+Hive-Consulting", Arg.Any<MongoDatabaseSettings>());
}
