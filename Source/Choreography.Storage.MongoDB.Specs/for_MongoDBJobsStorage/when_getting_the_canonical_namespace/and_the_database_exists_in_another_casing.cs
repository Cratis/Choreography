// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_the_canonical_namespace;

public class and_the_database_exists_in_another_casing : given.a_jobs_storage
{
    string _spelling;

    protected override IReadOnlyList<string> ExistingDatabases => ["scope+jobs+Hive-Consulting"];

    void Because() => _spelling = _storage.GetCanonicalNamespace("scope", "hive-consulting");

    [Fact] void should_return_the_storage_spelling() => _spelling.ShouldEqual("Hive-Consulting");
}
