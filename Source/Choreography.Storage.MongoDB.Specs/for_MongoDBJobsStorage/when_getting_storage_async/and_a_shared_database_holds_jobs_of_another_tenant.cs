// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;
using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_a_shared_database_holds_jobs_of_another_tenant : given.a_jobs_storage
{
    JobsStorage _first;
    JobsStorage _second;
    string[] _errors;
    int _errorsAfterAnotherCall;

    protected override IReadOnlyList<string> ExistingDatabases => ["app+jobs+Acme"];

    protected override bool HoldsJobs => true;

    protected override IReadOnlyList<string> SharedDatabases => ["app+jobs+acme"];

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
        _errors = _logger.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Message).ToArray();
        await _storage.GetForAsync("app", "acme");
        _errorsAfterAnotherCall = _logger.Entries.Count(entry => entry.Level == LogLevel.Error);
    }

    [Fact] void should_serve_both_from_one_database() => ReferenceEquals(_first, _second).ShouldBeTrue();

    [Fact]
    void should_log_one_error_naming_both()
    {
        _errors.Length.ShouldEqual(1);
        _errors[0].ShouldContain("'Acme'");
        _errors[0].ShouldContain("'acme'");
    }

    [Fact] void should_not_log_again_on_the_next_call() => _errorsAfterAnotherCall.ShouldEqual(_errors.Length);
}
