// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_a_success_was_stored_as_failed : given.a_job_that_completed_with_failures
{
    Result<int, RetryFailedStepsError> _result;

    void Establish()
    {
        _job.RetryFailedStepsAllowed = true;
        _job.CurrentState.CompletedStepsCounted = [_succeededId, _failedId];

        var succeeded = AddJobStep(_succeededId);
        succeeded.Setup(step => step.Retry(It.IsAny<GrainId>(), It.IsAny<int>())).ReturnsAsync(Result<StartJobStepError>.Failed(StartJobStepError.UnrecoverableFailedState));
        var stored = StoredJobStep(_succeededId);
        stored.IsPrepared = true;
        stored.Status = JobStepStatus.Failed;
        stored.StatusChanges =
        [
            new() { Status = JobStepStatus.Scheduled },
            new() { Status = JobStepStatus.CompletedSuccessfully },
            new() { Status = JobStepStatus.Failed, ExceptionMessages = ["Error reporting job step succeeded"] }
        ];
    }

    async Task Because() => _result = await _job.RetryFailed();

    [Fact] void should_only_reopen_the_failed_work() => _result.Match(count => count, error => -(int)error - 100).ShouldEqual(1);
    [Fact] void should_stay_running_until_the_reopened_step_finishes() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
}
