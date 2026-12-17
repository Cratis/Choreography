// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage;

public class and_the_namespace_is_asked_for_in_two_casings : given.a_jobs_storage
{
    JobsStorage _first;
    JobsStorage _second;

    protected override IReadOnlyList<string> ExistingDatabases => ["admin", "app+jobs+Hive-Consulting"];

    void Because()
    {
        _first = _storage.GetFor("app", "Hive-Consulting");
        _second = _storage.GetFor("app", "hive-consulting");
    }

    [Fact] void should_give_the_same_storage() => ReferenceEquals(_second, _first).ShouldBeTrue();
}
