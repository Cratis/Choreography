// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage;

public class and_two_pairs_join_to_the_same_text : given.a_jobs_storage
{
    JobsStorage _first;
    JobsStorage _second;

    protected override Func<string, string, string>? Resolver => (scope, ns) => $"{scope.Replace('#', '_')}+jobs+{ns.Replace('#', '_')}+{scope.Length}";

    void Because()
    {
        _first = _storage.GetFor("org#west", "acme");
        _second = _storage.GetFor("org", "west#acme");
    }

    [Fact] void should_give_each_its_own_storage() => ReferenceEquals(_first, _second).ShouldBeFalse();

    [Fact]
    void should_open_both_databases()
    {
        _client.Received(1).GetDatabase("org_west+jobs+acme+8", Arg.Any<MongoDatabaseSettings>());
        _client.Received(1).GetDatabase("org+jobs+west_acme+3", Arg.Any<MongoDatabaseSettings>());
    }
}
