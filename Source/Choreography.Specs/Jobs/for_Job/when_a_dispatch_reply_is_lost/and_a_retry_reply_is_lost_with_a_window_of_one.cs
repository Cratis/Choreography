// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_a_dispatch_reply_is_lost;

public class and_a_retry_reply_is_lost_with_a_window_of_one : given.a_job_with_a_window_of_one
{
    int _startedBeforeTheReport;
    int _failedBeforeTheReport;

    void Establish() => LoseTheReplyOfRetry(0, 2, StartJobStepError.AlreadyStarted);

    async Task Because()
    {
        await Fail(0);
        await _job.RetryDueSteps();
        _startedBeforeTheReport = Started;
        _failedBeforeTheReport = _job.CurrentState.Progress.FailedSteps;
        RequestWasReportedAs(2);
        await Succeed(0);
    }

    [Fact] void should_not_start_the_waiting_step_while_the_step_holds_its_place() => _startedBeforeTheReport.ShouldEqual(1);
    [Fact] void should_not_count_a_failure_for_the_lost_reply() => _failedBeforeTheReport.ShouldEqual(0);
    [Fact] void should_count_the_success_once() => _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(1);
    [Fact] void should_not_count_a_failure_afterwards() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);
    [Fact] void should_start_the_waiting_step_once_the_place_is_free() => StartsOf(1).ShouldEqual(1);
}
