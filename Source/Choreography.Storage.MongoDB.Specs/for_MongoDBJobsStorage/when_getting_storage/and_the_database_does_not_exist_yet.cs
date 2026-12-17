// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage;

public class and_the_database_does_not_exist_yet : given.a_jobs_storage
{
    void Because() => _storage.GetFor("app", "Hive-Consulting");

    [Fact] void should_open_the_database_as_named() => _client.Received(1).GetDatabase("app+jobs+Hive-Consulting", Arg.Any<global::MongoDB.Driver.MongoDatabaseSettings>());
    [Fact] void should_not_warn() => _logger.Entries.Where(entry => entry.Level == LogLevel.Warning).ShouldBeEmpty();
}
