// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;
using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_a_shared_database_is_separated : given.a_jobs_storage
{
    JobsStorage _first;
    JobsStorage _second;
    int _errors;
    int _separations;
    int _errorsAfterAnotherCall;

    protected override IReadOnlyList<string> ExistingDatabases => ["app+jobs+Acme"];

    protected override bool HoldsJobs => true;

    protected override IReadOnlyList<string> SharedDatabases => ["app+jobs+acme"];

    protected override bool SeparateNamespaces => true;

    protected override ITenancy Tenancy
    {
        get
        {
            var tenancy = Substitute.For<ITenancy>();
            tenancy.TenantFor("app", Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
            return tenancy;
        }
    }

    async Task Because()
    {
        _first = await _storage.GetForAsync("app", "Acme");
        _second = await _storage.GetForAsync("app", "acme");
        _separations = _logger.Entries.Count(entry => entry.Level == LogLevel.Information &&
            entry.Message.Contains("'Acme'", StringComparison.Ordinal) && entry.Message.Contains("'acme'", StringComparison.Ordinal));
        _errors = _logger.Entries.Count(entry => entry.Level == LogLevel.Error);
        await AnotherSilo().GetForAsync("app", "acme");
        _errorsAfterAnotherCall = _logger.Entries.Count(entry => entry.Level == LogLevel.Error);
    }

    [Fact] void should_serve_each_tenant_from_a_different_storage() => ReferenceEquals(_first, _second).ShouldBeFalse();

    [Fact] void should_log_the_partitioned_collision_as_information() => _separations.ShouldEqual(1);

    [Fact] void should_log_one_error_for_unowned_legacy_jobs() => _errors.ShouldEqual(1);

    [Fact] void should_not_log_again_from_another_storage_instance() => _errorsAfterAnotherCall.ShouldEqual(1);
}
