// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_a_step_failed_to_start : given.a_job_that_completed_with_failures
{
    Result<int, RetryFailedStepsError> _result;

    void Establish()
    {
        _job.RetryFailedStepsAllowed = true;
        var step = StoredJobStep(_failedId);
        step.Status = JobStepStatus.Failed;
        step.StatusChanges.Add(new() { Status = JobStepStatus.Failed });
    }

    async Task Because() => _result = await _job.RetryFailed();

    [Fact] void should_run_the_step_again() => _result.Match(count => count, error => -(int)error - 100).ShouldEqual(1);
    [Fact] void should_start_the_step() => _failed.Verify(_ => _.Retry(It.IsAny<GrainId>(), It.IsAny<int>()), Times.Once);
}
