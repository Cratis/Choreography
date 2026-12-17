// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_the_step_confirmed_it_never_launched : given.a_job_with_a_journaled_dispatch
{
    Result<int, RetryFailedStepsError> _result;

    async Task Establish()
    {
        await RecordNotLaunched(1);
        _failed.Setup(_ => _.Retry(It.IsAny<GrainId>(), 2)).ReturnsAsync(StartJobStepError.AlreadyStarted);
    }

    async Task Because() => _result = await _job.RetryFailed();

    [Fact]
    void should_reopen_and_run_the_confirmed_non_start()
    {
        _result.ShouldEqual(Result.Success<int, RetryFailedStepsError>(1));
        _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
        _failed.Verify(_ => _.Retry(It.IsAny<GrainId>(), 2), Times.Once);
    }
}
