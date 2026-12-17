// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_the_canonical_namespace;

public class and_a_resolver_keeps_the_casings_apart : given.a_jobs_storage
{
    string[] _spellings;

    protected override IReadOnlyList<string> ExistingDatabases => ["a-hive", "b-Hive"];

    protected override Func<string, string, string> Resolver => (_, name) => name == "hive" ? $"a-{name}" : $"b-{name}";

    void Because() => _spellings =
    [
        _storage.GetCanonicalNamespace("scope", "hive"),
        _storage.GetCanonicalNamespace("scope", "Hive")
    ];

    [Fact] void should_return_the_storage_spellings() => _spellings.AsEnumerable().ShouldEqual(["hive", "Hive"]);
}
