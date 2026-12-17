// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_the_canonical_namespace;

public class and_the_candidate_would_redirect_again : given.a_jobs_storage
{
    string[] _spellings;

    protected override IReadOnlyList<string> ExistingDatabases => ["AAAaaa"];

    protected override Func<string, string, string> Resolver => (_, _) => "aaaAAA";

    void Because() => _spellings =
    [
        _storage.GetCanonicalNamespace("scope", "aaa"),
        _storage.GetCanonicalNamespace("scope", "AAA")
    ];

    [Fact] void should_return_the_storage_spellings() => _spellings.AsEnumerable().ShouldEqual(["aaa", "AAA"]);
}
