// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_ExistingDatabaseSpelling.given;

public class a_spelling : Specification
{
    protected IMongoClient _client;
    protected SettableTimeProvider _time;

    private protected ExistingDatabaseSpelling _spelling;

    protected virtual IReadOnlyList<string> ExistingDatabases => [];

    void Establish()
    {
        _time = new SettableTimeProvider();
        _spelling = new ExistingDatabaseSpelling(_time);
        _client = Substitute.For<IMongoClient>();
        _client.ListDatabaseNames(Arg.Any<CancellationToken>()).Returns(_ => Cursor());
        _client.ListDatabaseNamesAsync(Arg.Any<CancellationToken>()).Returns(_ => Cursor());
    }

    IAsyncCursor<string> Cursor()
    {
        var cursor = Substitute.For<IAsyncCursor<string>>();
        cursor.Current.Returns(ExistingDatabases);
        cursor.MoveNext(Arg.Any<CancellationToken>()).Returns(true, false);
        cursor.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(true, false);
        return cursor;
    }
}
