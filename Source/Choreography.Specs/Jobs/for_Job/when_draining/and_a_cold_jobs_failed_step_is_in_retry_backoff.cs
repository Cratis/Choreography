// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_Job.when_draining;

public class and_a_cold_jobs_failed_step_is_in_retry_backoff : given.a_cold_job_with_a_step_in_retry_backoff
{
    JobDrainStatus _drained;

    async Task Because() => _drained = await _job.StopAndDrain(TimeSpan.FromSeconds(5));

    [Fact]
    async Task should_settle_with_the_failed_attempt_counted_instead_of_retried()
    {
        _drained.ShouldEqual(JobDrainStatus.Drained);
        _job.CurrentState.Progress.FailedSteps.ShouldEqual(1);
        _job.CurrentState.Progress.StoppedSteps.ShouldEqual(1);
        _job.StoppedCount.ShouldEqual(1);
        var record = (await _journal.ReadStep(_jobId, _execution, _firstId)).AsT0!;
        record.Attempt.ShouldEqual(1);
        record.Outcome.ShouldEqual(JobStepDispatchOutcome.Failed);
        record.Counted.ShouldBeTrue();
    }
}
