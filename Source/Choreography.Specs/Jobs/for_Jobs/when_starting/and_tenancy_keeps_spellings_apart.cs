// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.Choreography.Jobs.for_Jobs.when_starting;

public class and_tenancy_keeps_spellings_apart : given.jobs_in_a_storage_with_another_spelling
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        var tenancy = Substitute.For<ITenancy>();
        tenancy.TenantFor(Arg.Any<string>(), Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
        services.AddSingleton(tenancy);
    }

    Task Because() => _jobs.Start<INullJobWithSomeRequest, SomeJobRequest>(_otherSpelling, _id, _request);

    [Fact] void should_start_the_job_under_the_requested_tenant() => _otherJob.Received(1).Start(_request);
    [Fact] void should_not_start_the_job_under_the_other_tenant() => _job.DidNotReceive().Start(_request);
}
