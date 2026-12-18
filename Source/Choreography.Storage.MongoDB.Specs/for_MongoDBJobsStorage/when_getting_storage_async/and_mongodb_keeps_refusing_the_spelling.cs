// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_mongodb_keeps_refusing_the_spelling : given.a_jobs_storage
{
    Exception? _error;

    void Establish()
    {
        _client.ListDatabaseNamesAsync(Arg.Any<CancellationToken>()).Returns(
            _ => Task.FromException<IAsyncCursor<string>>(new MongoException("Database listing failed.")));
        _namespaceRecords.RefusedSpelling = "app+jobs+acme";
    }

    async Task Because() => _error = await Record.ExceptionAsync(() => _storage.GetForAsync("app", "acme").AsTask());

    [Fact] void should_surface_the_mongodb_failure() => _error.ShouldBeOfExactType<MongoException>();
}
