// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_the_failed_steps_cannot_be_started_again : given.a_job_that_completed_with_failures
{
    Result<int, RetryFailedStepsError> _result;

    void Establish()
    {
        _job.RetryFailedStepsAllowed = true;
        _failed.Setup(_ => _.Retry(It.IsAny<GrainId>(), It.IsAny<int>())).ReturnsAsync(Result<StartJobStepError>.Failed(StartJobStepError.NotPrepared));
    }

    async Task Because() => _result = await _job.RetryFailed();

    [Fact] void should_report_that_it_could_not_start() => _result.Match(count => -1, error => (int)error).ShouldEqual((int)RetryFailedStepsError.CouldNotStart);
    [Fact] void should_not_report_the_step_as_redone() => _result.IsSuccess.ShouldBeFalse();
}
