// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_under_another_spelling;

public class and_starting : given.a_manager_under_another_spelling
{
    readonly JobId _id = JobId.New();
    readonly SomeJobRequest _request = new(42);
    Mock<INullJobWithSomeRequest> _localJob;

    void Establish()
    {
        _localJob = AddJob<INullJobWithSomeRequest>(_id);
        _localJob.Setup(job => job.Start(_request)).ReturnsAsync(Result.Success<StartJobError>());
        _canonicalManager.Setup(manager => manager.Start<INullJobWithSomeRequest, SomeJobRequest>(_id, _request))
            .ReturnsAsync(Result.Success<JobId, StartJobError>(_id));
    }

    Task Because() => _manager.Start<INullJobWithSomeRequest, SomeJobRequest>(_id, _request);

    [Fact] void should_forward_the_start() =>
        _canonicalManager.Verify(manager => manager.Start<INullJobWithSomeRequest, SomeJobRequest>(_id, _request), Times.Once);
    [Fact] void should_not_start_a_local_job() => _localJob.VerifyNoOtherCalls();
}
