// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_a_dispatch_reply_is_lost;

public class and_the_retry_request_never_reached_the_step : given.a_job_with_a_window_of_one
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
        StoreTheFailureOf(0, 1);
        await _job.RunWatchdog();
    }

    [Fact] void should_keep_the_job_running() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
    [Fact] void should_send_the_same_attempt_again() => RetriesOf(0, 2).ShouldEqual(2);
    [Fact] void should_not_count_a_failure() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);
}
