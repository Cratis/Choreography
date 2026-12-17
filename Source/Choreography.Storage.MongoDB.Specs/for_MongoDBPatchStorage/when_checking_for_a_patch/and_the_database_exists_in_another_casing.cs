// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBPatchStorage.when_checking_for_a_patch;

public class and_the_database_exists_in_another_casing : given.a_patch_storage
{
    protected override IReadOnlyList<string> ExistingDatabases => ["Choreography"];

    async Task Because() => await _storage.Has("p");

    [Fact] void should_open_the_database_under_the_spelling_it_has() => _client.Received(1).GetDatabase("Choreography", Arg.Any<MongoDatabaseSettings>());
    [Fact] void should_not_list_synchronously() => _client.DidNotReceive().ListDatabaseNames(Arg.Any<CancellationToken>());
}
