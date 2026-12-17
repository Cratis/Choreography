// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_the_canonical_namespace;

public class and_resolving_the_candidate_throws : given.a_jobs_storage
{
    bool _candidateFailed;
    string _first;
    string _second;

    protected override IReadOnlyList<string> ExistingDatabases => ["A-Hive"];

    protected override Func<string, string, string> Resolver => (_, name) =>
    {
        if (name == "Hive" && !_candidateFailed)
        {
            _candidateFailed = true;
            throw new InvalidOperationException("The resolver is temporarily unavailable.");
        }

        return $"A-{name}";
    };

    void Because()
    {
        _first = _storage.GetCanonicalNamespace("scope", "hive");
        _second = _storage.GetCanonicalNamespace("scope", "hive");
    }

    [Fact] void should_keep_the_requested_spelling_when_the_resolver_fails() => _first.ShouldEqual("hive");
    [Fact] void should_use_the_stored_spelling_after_the_resolver_recovers() => _second.ShouldEqual("Hive");
}
