// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_ExistingDatabaseSpelling.when_finding_the_spelling;

public class of_two_databases_that_exist : given.a_spelling
{
    string _first;
    string _second;

    protected override IReadOnlyList<string> ExistingDatabases => ["admin", "app+jobs+Hive-Consulting", "app+jobs+Other"];

    void Because()
    {
        _first = _spelling.For(_client, "app+jobs+hive-consulting");
        _second = _spelling.For(_client, "app+jobs+other");
    }

    [Fact] void should_find_the_first_spelling() => _first.ShouldEqual("app+jobs+Hive-Consulting");
    [Fact] void should_find_the_second_spelling() => _second.ShouldEqual("app+jobs+Other");
    [Fact] void should_list_the_databases_once() => _client.Received(1).ListDatabaseNames(Arg.Any<CancellationToken>());
}
