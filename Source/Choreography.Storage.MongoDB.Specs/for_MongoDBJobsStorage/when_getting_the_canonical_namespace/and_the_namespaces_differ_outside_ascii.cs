// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_the_canonical_namespace;

public class and_the_namespaces_differ_outside_ascii : given.a_jobs_storage
{
    string[] _spellings;

    protected override IReadOnlyList<string> ExistingDatabases => ["scope+jobs+Café", "scope+jobs+CafÉ"];

    void Because() => _spellings =
    [
        _storage.GetCanonicalNamespace("scope", "café"),
        _storage.GetCanonicalNamespace("scope", "cafÉ")
    ];

    [Fact] void should_return_the_storage_spellings() => _spellings.AsEnumerable().ShouldEqual(["Café", "CafÉ"]);
}
