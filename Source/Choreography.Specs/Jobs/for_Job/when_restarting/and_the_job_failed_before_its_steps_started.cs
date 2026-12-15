// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

public class and_the_job_failed_before_its_steps_started : given.the_job
{
    JobStepId _jobStepId;
    Mock<given.ISomeJobStep> _jobStep;
    Result<StartJobError> _restart;

    void Establish()
    {
        _jobStepId = Guid.Parse("1a1a1a1a-0000-0000-0000-000000000099");
        _jobStep = AddJobStep(_jobStepId);
        _jobStep.Setup(_ => _.Start(It.IsAny<GrainId>())).ReturnsAsync(Result<StartJobStepError>.Failed(StartJobStepError.Completed));
        _jobStepStorage.CountForJob(Arg.Any<JobId>(), Arg.Any<JobStepStatus[]>()).Returns(Task.FromResult(Cratis.Monads.Catch<int>.Success(0)));
        _jobStepStorage.RemoveAllForJob(Arg.Any<JobId>()).Returns(Task.FromResult(Cratis.Monads.Catch.Success()));
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.Request = new given.SomeRequest();
    }

    async Task Because() => _restart = await _job.Restart();

    [Fact] void should_accept_the_restart() => _restart.IsSuccess.ShouldBeTrue();
    [Fact] void should_leave_the_failed_status() => _job.CurrentState.Status.ShouldNotEqual(JobStatus.Failed);
    [Fact] void should_start_the_step() => _jobStep.Verify(_ => _.Start(It.IsAny<GrainId>()), Times.Once);
}
