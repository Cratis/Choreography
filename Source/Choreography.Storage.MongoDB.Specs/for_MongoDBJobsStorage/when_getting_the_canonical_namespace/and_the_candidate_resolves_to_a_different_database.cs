// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_the_canonical_namespace;

public class and_the_candidate_resolves_to_a_different_database : given.a_jobs_storage
{
    string _spelling;

    protected override IReadOnlyList<string> ExistingDatabases => ["A-Hive", "B-Hive"];

    protected override Func<string, string, string> Resolver => (_, name) => name == "hive" ? $"A-{name}" : $"B-{name}";

    void Because() => _spelling = _storage.GetCanonicalNamespace("scope", "hive");

    [Fact] void should_return_the_storage_spelling() => _spelling.ShouldEqual("hive");
}
