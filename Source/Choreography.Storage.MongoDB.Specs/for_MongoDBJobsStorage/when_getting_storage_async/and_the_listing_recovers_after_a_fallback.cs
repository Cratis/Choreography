// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_the_listing_recovers_after_a_fallback : given.a_jobs_storage
{
    JobsStorage _resolved;

    protected override IReadOnlyList<string> ExistingDatabases => ["app+jobs+Acme"];

    void Establish()
    {
        _client.ListDatabaseNamesAsync(Arg.Any<CancellationToken>()).Returns(
            _ => throw new MongoException("Database listing failed."),
            _ => DatabaseNamesCursor());
        _namespaceRecords.RefusedSpelling = "app+jobs+acme";
    }

    async Task Because() => _resolved = await _storage.GetForAsync("app", "acme");

    [Fact] void should_open_the_existing_spelling() =>
        _client.Received(1).GetDatabase("app+jobs+Acme", Arg.Any<MongoDatabaseSettings>());

    [Fact] void should_not_keep_the_fallback_handle() => ReferenceEquals(_resolved, _storage.GetFor("app", "acme")).ShouldBeTrue();
}
