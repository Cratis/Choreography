// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage;

/// <summary>
/// MongoDB refuses a second database whose name differs from an existing one only in case, so the jobs of a namespace
/// asked for as "hive-consulting" are stored in the "Hive-Consulting" database that already holds them.
/// </summary>
public class and_the_database_exists_in_another_casing : given.a_jobs_storage
{
    protected override IReadOnlyList<string> ExistingDatabases => ["admin", "app+jobs+Hive-Consulting"];

    void Because() => _storage.GetFor("app", "hive-consulting");

    [Fact] void should_open_the_database_under_the_spelling_it_has() => _client.Received(1).GetDatabase("app+jobs+Hive-Consulting", Arg.Any<global::MongoDB.Driver.MongoDatabaseSettings>());
    [Fact] void should_not_open_a_second_spelling() => _client.DidNotReceive().GetDatabase("app+jobs+hive-consulting", Arg.Any<global::MongoDB.Driver.MongoDatabaseSettings>());

    [Fact]
    void should_warn_that_the_namespace_shares_the_existing_database()
    {
        var warnings = _logger.Entries.Where(entry => entry.Level == LogLevel.Warning).ToArray();
        warnings.Length.ShouldEqual(1);
        warnings[0].Message.ShouldContain("hive-consulting");
        warnings[0].Message.ShouldContain("app+jobs+Hive-Consulting");
    }
}
