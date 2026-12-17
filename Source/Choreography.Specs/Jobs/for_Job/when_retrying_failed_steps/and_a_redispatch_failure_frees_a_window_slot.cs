// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.for_Job.given;
using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_a_redispatch_failure_frees_a_window_slot : given.a_job_that_completed_with_failures
{
    Mock<ISomeJobStep> _waiting;
    Result<int, RetryFailedStepsError> _result;

    protected override JobsOptions CreateOptions() => new() { JobWatchdogInterval = TimeSpan.Zero };

    void Establish()
    {
        _job.RetryFailedStepsAllowed = true;
        _job.Window = 1;
        _job.CurrentState.Progress.TotalSteps = 3;
        _job.CurrentState.Progress.FailedSteps = 2;
        _failed.Setup(step => step.Retry(It.IsAny<GrainId>(), It.IsAny<int>())).ReturnsAsync(Result<StartJobStepError>.Failed(StartJobStepError.NotPrepared));

        var waitingId = JobStepId.New();
        _waiting = AddJobStep(waitingId);
        _waiting.Setup(step => step.Retry(It.IsAny<GrainId>(), It.IsAny<int>())).ReturnsAsync(Result<StartJobStepError>.Failed(StartJobStepError.AlreadyStarted));
        StoredJobStep(waitingId).Status = JobStepStatus.CompletedWithFailure;
    }

    async Task Because() => _result = await _job.RetryFailed();

    [Fact] void should_fill_the_slot_with_the_waiting_step() => _waiting.Verify(step => step.Retry(It.IsAny<GrainId>(), 2), Times.Once);
    [Fact] void should_report_the_redispatch_failure() => _result.Match(_ => (RetryFailedStepsError?)null, error => error).ShouldEqual(RetryFailedStepsError.CouldNotStart);
}
