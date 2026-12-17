// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_ExistingDatabaseSpelling.when_pinning;

public class a_database_name : given.a_spelling
{
    string _resolved;

    void Establish() => _spelling.Pin("app+jobs+Acme");

    async Task Because() => _resolved = await _spelling.ForAsync(_client, "app+jobs+acme");

    [Fact]
    async Task should_resolve_the_pinned_spelling_without_listing()
    {
        _resolved.ShouldEqual("app+jobs+Acme");
        await _client.DidNotReceive().ListDatabaseNamesAsync(Arg.Any<CancellationToken>());
    }

    [Fact] void should_not_list_synchronously() => _client.DidNotReceive().ListDatabaseNames(Arg.Any<CancellationToken>());
}
