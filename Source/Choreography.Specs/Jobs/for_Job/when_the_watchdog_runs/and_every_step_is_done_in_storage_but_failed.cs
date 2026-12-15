// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_every_step_is_done_in_storage_but_failed : given.a_running_job_with_steps
{
    void Establish()
    {
        StoredJobStep(_stepIds[0]).Status = JobStepStatus.CompletedWithFailure;
        StoredJobStep(_stepIds[1]).Status = JobStepStatus.Failed;
    }

    Task Because() => _job.RunWatchdog();

    [Fact] void should_finalize_the_job_with_failures() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedWithFailures);
    [Fact] void should_count_a_step_that_completed_with_failure_and_one_that_failed_as_failed() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(2);
    [Fact] void should_count_no_success() => _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(0);
    [Fact] void should_tell_the_job_that_all_steps_are_completed_once() => _job.AllStepsCompletedCount.ShouldEqual(1);
}
