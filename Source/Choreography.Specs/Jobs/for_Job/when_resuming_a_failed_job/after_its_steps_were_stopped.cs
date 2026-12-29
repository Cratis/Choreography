// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class after_its_steps_were_stopped : given.a_running_job_with_two_steps
{
    Result<ResumeJobSuccess, ResumeJobError> _whileAStepRuns;
    Result<ResumeJobSuccess, ResumeJobError> _result;
    JobStatus _statusWhileAStepRuns;

    async Task Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.Failed });
        DrainsAs(_first, _firstId, JobStepStatus.Stopped, Stopped);
        DoesNotDrain(_second);
        await _job.Stop();
        _whileAStepRuns = await _job.ResumeFailed();
        _statusWhileAStepRuns = _job.CurrentState.Status;
        DrainsAs(_second, _secondId, JobStepStatus.Stopped, Stopped);
        _first.Invocations.Clear();
        _second.Invocations.Clear();
    }

    async Task Because() => _result = await _job.ResumeFailed();

    [Fact] void should_refuse_while_a_step_still_runs() => _whileAStepRuns.IsSuccess.ShouldBeFalse();
    [Fact] void should_stay_failed_while_a_step_still_runs() => _statusWhileAStepRuns.ShouldEqual(JobStatus.Failed);
    [Fact] void should_resume_once_every_step_stopped() => _result.IsSuccess.ShouldBeTrue();
    [Fact] void should_start_the_first_stopped_step_again() => _first.Verify(_ => _.Start(It.IsAny<GrainId>()), Times.Once);
    [Fact] void should_start_the_second_stopped_step_again() => _second.Verify(_ => _.Start(It.IsAny<GrainId>()), Times.Once);
}
