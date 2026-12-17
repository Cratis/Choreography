// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage;

public class and_the_namespace_is_asked_for_in_two_casings : given.a_jobs_storage
{
    JobsStorage _first;
    JobsStorage _second;

    void Because()
    {
        _first = _storage.GetFor("app", "Hive-Consulting");
        _second = _storage.GetFor("app", "hive-consulting");
        _storage.GetFor("app", "hive-consulting");
    }

    [Fact] void should_give_the_same_storage() => ReferenceEquals(_second, _first).ShouldBeTrue();

    [Fact]
    void should_open_one_database()
    {
        _client.Received(1).GetDatabase("app+jobs+Hive-Consulting", Arg.Any<MongoDatabaseSettings>());
        _client.DidNotReceive().GetDatabase("app+jobs+hive-consulting", Arg.Any<MongoDatabaseSettings>());
    }

    [Fact]
    void should_warn_once_that_the_second_casing_shares_it()
    {
        var warnings = _logger.Entries.Where(entry => entry.Level == LogLevel.Warning).ToArray();
        warnings.Length.ShouldEqual(1);
        warnings[0].Message.ShouldContain("hive-consulting");
        warnings[0].Message.ShouldContain("app+jobs+Hive-Consulting");
    }
}
