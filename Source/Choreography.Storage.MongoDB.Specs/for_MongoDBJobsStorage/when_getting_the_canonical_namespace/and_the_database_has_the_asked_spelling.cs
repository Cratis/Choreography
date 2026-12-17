// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_the_canonical_namespace;

public class and_the_database_has_the_asked_spelling : given.a_jobs_storage
{
    string _spelling;

    protected override IReadOnlyList<string> ExistingDatabases => ["scope+jobs+hive-consulting"];

    void Because() => _spelling = _storage.GetCanonicalNamespace("scope", "hive-consulting");

    [Fact] void should_return_the_storage_spelling() => _spelling.ShouldEqual("hive-consulting");
}
