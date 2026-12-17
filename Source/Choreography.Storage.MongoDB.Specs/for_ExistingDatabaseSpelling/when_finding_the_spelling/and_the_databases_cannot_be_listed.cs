// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_ExistingDatabaseSpelling.when_finding_the_spelling;

public class and_the_databases_cannot_be_listed : given.a_spelling
{
    string[] _names;

    void Establish() => _client.ListDatabaseNames(Arg.Any<CancellationToken>()).Returns(_ => throw new MongoClientException("not authorized"));

    void Because() => _names = [_spelling.For(_client, "x"), _spelling.For(_client, "x")];

    [Fact] void should_use_the_name_as_given() => _names.ShouldContainOnly("x", "x");
    [Fact] void should_not_ask_again_within_the_interval() => _client.Received(1).ListDatabaseNames(Arg.Any<CancellationToken>());
}
