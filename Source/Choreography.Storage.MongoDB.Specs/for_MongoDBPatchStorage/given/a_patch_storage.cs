// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBPatchStorage.given;

public class a_patch_storage : Specification
{
    protected IMongoClient _client;
    protected MongoDBPatchStorage _storage;

    protected virtual IReadOnlyList<string> ExistingDatabases => [];

    void Establish()
    {
        _client = Substitute.For<IMongoClient>();
        _client.ListDatabaseNamesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            var cursor = Substitute.For<IAsyncCursor<string>>();
            cursor.Current.Returns(ExistingDatabases);
            cursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(true, false);
            return cursor;
        });
        _storage = new MongoDBPatchStorage(_client, Options.Create(new MongoDBPatchStorageOptions { DatabaseName = "choreography" }));
    }
}
