// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage;

public class and_namespaces_differ_only_outside_ascii : given.a_jobs_storage
{
    JobsStorage _first;
    JobsStorage _second;

    protected override IReadOnlyList<string> ExistingDatabases => ["admin", "app+jobs+Café"];

    void Because()
    {
        _first = _storage.GetFor("app", "Café");
        _second = _storage.GetFor("app", "CafÉ");
    }

    [Fact] void should_give_each_its_own_storage() => ReferenceEquals(_first, _second).ShouldBeFalse();

    [Fact]
    void should_open_both_databases()
    {
        _client.Received(1).GetDatabase("app+jobs+Café", Arg.Any<MongoDatabaseSettings>());
        _client.Received(1).GetDatabase("app+jobs+CafÉ", Arg.Any<MongoDatabaseSettings>());
    }
}
