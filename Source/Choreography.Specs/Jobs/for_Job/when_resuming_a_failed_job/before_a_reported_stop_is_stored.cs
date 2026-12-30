// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class before_a_reported_stop_is_stored : given.a_running_job_with_two_steps
{
    Result<ResumeJobSuccess, ResumeJobError> _result;

    async Task Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.Failed });
        DrainsAs(_first, _firstId, JobStepStatus.Stopped, Stopped);
        DoesNotDrain(_second);
        await _job.Stop();
        await _job.OnStepStopped(_secondId, Stopped);
        _second.Invocations.Clear();
    }

    async Task Because() => _result = await _job.ResumeFailed();

    [Fact] void should_not_have_stored_the_stop_yet() => StoredJobStep(_secondId).Status.ShouldEqual(JobStepStatus.Running);
    [Fact] void should_resume() => _result.IsSuccess.ShouldBeTrue();
    [Fact] void should_start_the_step_again() => _second.Verify(_ => _.Start(It.IsAny<GrainId>()), Times.Once);
    [Fact] void should_not_count_the_stop() => _job.CurrentState.Progress.StoppedSteps.ShouldEqual(0);
}
