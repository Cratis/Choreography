// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_the_database_is_created_by_the_first_call : given.a_jobs_storage
{
    string _canonical;

    protected override IReadOnlyList<string> ExistingDatabases => [];

    async Task Because()
    {
        await _storage.GetForAsync("app", "Acme");
        _canonical = _storage.GetCanonicalNamespace("app", "acme");
    }

    [Fact] void should_return_the_first_spelling() => _canonical.ShouldEqual("Acme");

    [Fact]
    async Task should_list_databases_once()
    {
        await _client.Received(1).ListDatabaseNamesAsync(Arg.Any<CancellationToken>());
    }

    [Fact] void should_not_list_synchronously() => _client.DidNotReceive().ListDatabaseNames(Arg.Any<CancellationToken>());
}
