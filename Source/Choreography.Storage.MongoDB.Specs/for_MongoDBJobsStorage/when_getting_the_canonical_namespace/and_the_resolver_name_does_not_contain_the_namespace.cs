// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_the_canonical_namespace;

public class and_the_resolver_name_does_not_contain_the_namespace : given.a_jobs_storage
{
    string _spelling;

    protected override IReadOnlyList<string> ExistingDatabases => ["shared"];

    protected override Func<string, string, string> Resolver => (_, _) => "Shared";

    void Because() => _spelling = _storage.GetCanonicalNamespace("scope", "hive");

    [Fact] void should_return_the_storage_spelling() => _spelling.ShouldEqual("hive");
}
