// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_a_further_write_would_fail_after_reopening : given.a_job_that_completed_with_failures
{
    Result<int, RetryFailedStepsError> _result;

    void Establish()
    {
        _job.RetryFailedStepsAllowed = true;
        _job.FailWrites = true;
    }

    async Task Because() => _result = await _job.RetryFailed();

    [Fact] void should_report_the_retried_step() => _result.AsT0.ShouldEqual(1);
    [Fact] void should_dispatch_the_retried_step() => _failed.Verify(step => step.Retry(It.IsAny<GrainId>(), It.IsAny<int>()), Times.Once);
}
