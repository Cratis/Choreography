// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;
using Cratis.Monads;
using Moq;
using Orleans.TestKit;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_under_another_spelling;

public class and_tenancy_keeps_spellings_apart : given.a_manager_under_another_spelling
{
    readonly JobId _id = JobId.New();
    readonly SomeJobRequest _request = new(42);
    Mock<INullJobWithSomeRequest> _localJob;

    protected override void BeforeActivation()
    {
        base.BeforeActivation();
        var tenancy = Substitute.For<ITenancy>();
        tenancy.TenantFor(Arg.Any<string>(), Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
        _silo.AddService(tenancy);
    }

    void Establish()
    {
        _localJob = AddJob<INullJobWithSomeRequest>(_id);
        _localJob.Setup(job => job.Start(_request)).ReturnsAsync(Result.Success<StartJobError>());
        _canonicalManager.Setup(manager => manager.Start<INullJobWithSomeRequest, SomeJobRequest>(_id, _request))
            .ReturnsAsync(Result.Success<JobId, StartJobError>(_id));
    }

    Task Because() => _manager.Start<INullJobWithSomeRequest, SomeJobRequest>(_id, _request);

    [Fact] void should_start_the_local_job() => _localJob.Verify(job => job.Start(_request), Times.Once);
    [Fact] void should_not_forward_to_another_tenant() => _canonicalManager.VerifyNoOtherCalls();
}
