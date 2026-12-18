// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;
using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_the_same_namespace_arrives_in_two_casings : given.a_jobs_storage
{
    JobsStorage _first;
    JobsStorage? _second;
    Exception? _refusal;

    protected override ITenancy Tenancy
    {
        get
        {
            var tenancy = Substitute.For<ITenancy>();
            tenancy.TenantFor("app", Arg.Any<string>()).Returns("tenant-acme");
            return tenancy;
        }
    }

    async Task Because()
    {
        _first = await _storage.GetForAsync("app", "Acme");
        _refusal = await Record.ExceptionAsync(async () => _second = await _storage.GetForAsync("app", "acme"));
    }

    [Fact] void should_share_one_database() => ReferenceEquals(_first, _second).ShouldBeTrue();
    [Fact] void should_not_refuse() => _refusal.ShouldBeNull();
    [Fact] void should_not_log_an_error() => _logger.Entries.Where(entry => entry.Level == LogLevel.Error).ShouldBeEmpty();
}
