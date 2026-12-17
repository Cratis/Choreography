// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_ExistingDatabaseSpelling.when_finding_the_spelling_asynchronously;

public class of_a_database_that_exists_in_another_casing : given.a_spelling
{
    string _name;

    protected override IReadOnlyList<string> ExistingDatabases => ["app+jobs+Hive-Consulting"];

    async Task Because() => _name = await _spelling.ForAsync(_client, "app+jobs+hive-consulting");

    [Fact] void should_find_the_existing_spelling() => _name.ShouldEqual("app+jobs+Hive-Consulting");
    [Fact] async Task should_list_asynchronously() => await _client.Received(1).ListDatabaseNamesAsync(Arg.Any<CancellationToken>());
    [Fact] void should_not_list_synchronously() => _client.DidNotReceive().ListDatabaseNames(Arg.Any<CancellationToken>());
}
