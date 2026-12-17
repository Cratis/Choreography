// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage;

public class and_a_resolver_gives_namespaces_that_differ_only_by_case_different_names : given.a_jobs_storage
{
    JobsStorage _first;
    JobsStorage _second;

    protected override Func<string, string, string>? Resolver =>
        (scope, ns) => ns.Any(char.IsUpper) ? $"{scope}+jobs+{ns}+cased" : $"{scope}+jobs+{ns}";

    void Because()
    {
        _first = _storage.GetFor("app", "Acme");
        _second = _storage.GetFor("app", "acme");
    }

    [Fact] void should_give_each_its_own_storage() => ReferenceEquals(_first, _second).ShouldBeFalse();
    [Fact] void should_not_warn() => _logger.Entries.Where(entry => entry.Level == LogLevel.Warning).ShouldBeEmpty();

    [Fact]
    void should_open_both_databases()
    {
        _client.Received(1).GetDatabase("app+jobs+Acme+cased", Arg.Any<MongoDatabaseSettings>());
        _client.Received(1).GetDatabase("app+jobs+acme", Arg.Any<MongoDatabaseSettings>());
    }
}
