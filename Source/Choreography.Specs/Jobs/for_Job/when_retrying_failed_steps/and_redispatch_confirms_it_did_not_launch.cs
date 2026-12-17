// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_redispatch_confirms_it_did_not_launch : given.a_job_with_a_journaled_dispatch
{
    Result<int, RetryFailedStepsError> _result;

    async Task Establish()
    {
        await RecordNotLaunched(1);
        _failed.Setup(_ => _.Retry(It.IsAny<GrainId>(), 2)).Returns(async () =>
        {
            await RecordNotLaunched(2);
            return Result<StartJobStepError>.Failed(StartJobStepError.NotPrepared);
        });
    }

    async Task Because() => _result = await _job.RetryFailed();

    [Fact]
    void should_return_could_not_start_and_leave_one_failed_step()
    {
        _result.AsT1.ShouldEqual(RetryFailedStepsError.CouldNotStart);
        _job.CurrentState.Progress.FailedSteps.ShouldEqual(1);
        _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedWithFailures);
    }
}
