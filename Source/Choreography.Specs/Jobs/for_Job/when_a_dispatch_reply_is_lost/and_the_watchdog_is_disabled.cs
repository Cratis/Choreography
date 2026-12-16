// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_a_dispatch_reply_is_lost;

public class and_the_watchdog_is_disabled : given.a_job_with_a_window_of_one
{
    protected override int NumberOfSteps => 1;

    protected override JobsOptions CreateOptions() => new() { MaxStepAttempts = 3, StepRetryBackoff = TimeSpan.Zero, JobWatchdogInterval = TimeSpan.Zero };

    void Establish() => _steps[0].Setup(_ => _.Retry(It.IsAny<GrainId>(), It.IsAny<int>())).ThrowsAsync(new TimeoutException("The reply was lost"));

    async Task Because()
    {
        await Fail(0);
        await _job.RetryDueSteps();
    }

    [Fact] void should_count_the_failure_once() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(1);
    [Fact] void should_not_send_the_attempt_again() => RetriesOf(0, 2).ShouldEqual(1);
}
