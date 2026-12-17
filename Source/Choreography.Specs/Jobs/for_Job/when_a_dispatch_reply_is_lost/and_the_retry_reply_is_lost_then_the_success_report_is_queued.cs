// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_a_dispatch_reply_is_lost;

public class and_the_retry_reply_is_lost_then_the_success_report_is_queued : given.a_job_with_a_window_of_one
{
    void Establish()
    {
        LoseTheReplyOfRetry(0, 2, StartJobStepError.AlreadyStarted);
        CountStepsInStorage((JobStepStatus.Running, 1), (JobStepStatus.Scheduled, 1));
    }

    async Task Because()
    {
        await Fail(0);
        await _job.RetryDueSteps();
        await _job.RunWatchdog();
        RequestWasReportedAs(2);
        await Succeed(0);
    }

    [Fact] void should_send_the_same_attempt_again_once() => RetriesOf(0, 2).ShouldEqual(2);
    [Fact] void should_not_run_a_third_attempt() => RetriesOf(0, 3).ShouldEqual(0);
    [Fact] void should_not_count_a_failure() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);
    [Fact] void should_count_the_success_once() => _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(1);
    [Fact] void should_not_finalize_the_job() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
}
