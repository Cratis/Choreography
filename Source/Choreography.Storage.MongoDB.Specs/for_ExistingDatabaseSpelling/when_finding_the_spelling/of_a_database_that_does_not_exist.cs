// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_ExistingDatabaseSpelling.when_finding_the_spelling;

public class of_a_database_that_does_not_exist : given.a_spelling
{
    string[] _names;

    void Because()
    {
        var first = _spelling.For(_client, "x");
        var second = _spelling.For(_client, "x");
        _time.CurrentTime += TimeSpan.FromSeconds(11);
        _names = [first, second, _spelling.For(_client, "x")];
    }

    [Fact] void should_use_the_name_as_given() => _names.ShouldContainOnly("x", "x", "x");
    [Fact] void should_list_twice() => _client.Received(2).ListDatabaseNames(Arg.Any<CancellationToken>());
}
