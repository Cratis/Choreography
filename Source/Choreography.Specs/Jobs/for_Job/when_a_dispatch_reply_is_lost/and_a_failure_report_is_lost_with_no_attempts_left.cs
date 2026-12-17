// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_a_dispatch_reply_is_lost;

public class and_a_failure_report_is_lost_with_no_attempts_left : given.a_job_with_a_window_of_one
{
    protected override int NumberOfSteps => 1;

    protected override JobsOptions CreateOptions() => new() { MaxStepAttempts = 1 };

    void Establish()
    {
        StoreTheFailureOf(0, 1);
        CountStepsInStorage((JobStepStatus.CompletedWithFailure, 1));
    }

    async Task Because()
    {
        await _job.RunWatchdog();
        await Fail(0);
    }

    [Fact] void should_count_the_failure_once() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(1);
    [Fact] void should_complete_the_job_with_failures() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedWithFailures);
    [Fact] void should_tell_the_job_that_all_steps_are_completed_once() => _job.AllStepsCompletedCount.ShouldEqual(1);
}
