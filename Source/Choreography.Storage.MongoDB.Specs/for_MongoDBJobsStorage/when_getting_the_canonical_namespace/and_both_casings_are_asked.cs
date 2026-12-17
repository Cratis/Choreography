// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_the_canonical_namespace;

public class and_both_casings_are_asked : given.a_jobs_storage
{
    string[] _spellings;

    protected override IReadOnlyList<string> ExistingDatabases => ["scope+jobs+Hive-Consulting"];

    void Because() => _spellings =
    [
        _storage.GetCanonicalNamespace("scope", "Hive-Consulting"),
        _storage.GetCanonicalNamespace("scope", "hive-consulting")
    ];

    [Fact] void should_return_the_storage_spellings() => _spellings.AsEnumerable().ShouldEqual(["Hive-Consulting", "Hive-Consulting"]);
}
