// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.for_Job.given;
using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_an_earlier_execution_left_a_failed_step : given.a_job_that_completed_with_failures
{
    Mock<ISomeJobStep> _leftover;
    Result<int, RetryFailedStepsError> _result;

    void Establish()
    {
        _job.RetryFailedStepsAllowed = true;
        _job.CurrentState.ExecutionId = Guid.NewGuid();
        StoredJobStep(_failedId).ExecutionStamp = _job.CurrentState.ExecutionId;
        var leftoverId = JobStepId.New();
        _leftover = AddJobStep(leftoverId);
        _leftover.Setup(step => step.Retry(It.IsAny<GrainId>(), It.IsAny<int>())).ReturnsAsync(StartJobStepError.AlreadyStarted);
        var failed = StoredJobStep(leftoverId);
        failed.ExecutionStamp = Guid.NewGuid();
        failed.Status = JobStepStatus.CompletedWithFailure;
    }

    async Task Because() => _result = await _job.RetryFailed();

    [Fact] void should_not_retry_the_step_of_the_earlier_execution() => _leftover.Verify(step => step.Retry(It.IsAny<GrainId>(), It.IsAny<int>()), Times.Never);
    [Fact] void should_report_only_this_executions_failures() => _result.AsT0.ShouldEqual(1);
}
