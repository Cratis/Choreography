// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Job.when_stopping;

public class and_the_job_failed_with_live_steps : given.a_running_job_with_two_steps
{
    Result<StopJobError> _whileAStepRuns;
    Result<StopJobError> _result;

    async Task Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        DrainsAs(_first, _firstId, JobStepStatus.Stopped, Stopped);
        DoesNotDrain(_second);
        _whileAStepRuns = await _job.Stop();
        DrainsAs(_second, _secondId, JobStepStatus.Stopped, Stopped);
    }

    async Task Because() => _result = await _job.Stop();

    [Fact] void should_not_claim_to_be_stopped_while_a_step_still_runs() => (_whileAStepRuns.TryGetError(out var refusal) ? refusal : StopJobError.JobIsNotRunning).ShouldEqual(StopJobError.Unknown);
    [Fact] void should_say_that_the_job_is_not_running_once_every_step_stopped() => (_result.TryGetError(out var refusal) ? refusal : StopJobError.Unknown).ShouldEqual(StopJobError.JobIsNotRunning);
    [Fact] void should_stay_failed() => _job.CurrentState.Status.ShouldEqual(JobStatus.Failed);
}
