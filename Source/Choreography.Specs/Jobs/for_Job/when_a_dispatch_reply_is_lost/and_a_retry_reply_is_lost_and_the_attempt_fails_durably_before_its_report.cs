// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_a_dispatch_reply_is_lost;

public class and_a_retry_reply_is_lost_and_the_attempt_fails_durably_before_its_report : given.a_job_with_a_window_of_one
{
    protected override int NumberOfSteps => 1;

    void Establish()
    {
        LoseTheReplyOfRetry(0, 2, StartJobStepError.AlreadyStarted);
        CountStepsInStorage((JobStepStatus.CompletedWithFailure, 1));
    }

    async Task Because()
    {
        await Fail(0);
        await _job.RetryDueSteps();
        StoreTheFailureOf(0, 2);
        await _job.RunWatchdog();
        await _job.RetryDueSteps();
        await Fail(0, attempt: 2);
        await _job.RetryDueSteps();
    }

    [Fact] void should_keep_the_job_running() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
    [Fact] void should_run_the_third_attempt_once() => RetriesOf(0, 3).ShouldEqual(1);
    [Fact] void should_not_count_a_failure() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);
}
