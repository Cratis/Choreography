// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBPatchStorage.when_checking_for_a_patch;

public class and_the_database_does_not_exist_yet : given.a_patch_storage
{
    async Task Because()
    {
        await _storage.Has("p");
        await _storage.Has("p");
    }

    [Fact] void should_open_the_database_as_named() => _client.Received(2).GetDatabase("choreography", Arg.Any<MongoDatabaseSettings>());
    [Fact] void should_list_once() => _client.Received(1).ListDatabaseNamesAsync(Arg.Any<CancellationToken>());
}
