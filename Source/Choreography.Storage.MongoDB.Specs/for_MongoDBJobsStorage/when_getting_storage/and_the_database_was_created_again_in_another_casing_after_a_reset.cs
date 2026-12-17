// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage;

public class and_the_database_was_created_again_in_another_casing_after_a_reset : given.a_jobs_storage
{
    IReadOnlyList<string> _existing = ["admin", "app+jobs+Tenant"];

    protected override IReadOnlyList<string> ExistingDatabases => _existing;

    void Establish() => _storage.GetFor("app", "other");

    void Because()
    {
        _existing = ["admin", "app+jobs+tenant"];
        _storage.Reset();
        _storage.GetFor("app", "tenant");
    }

    [Fact] void should_open_the_database_under_its_new_spelling() => _client.Received(1).GetDatabase("app+jobs+tenant", Arg.Any<MongoDatabaseSettings>());
    [Fact] void should_not_open_the_old_spelling() => _client.DidNotReceive().GetDatabase("app+jobs+Tenant", Arg.Any<MongoDatabaseSettings>());
}
