// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_the_dispatch_never_confirmed_it_did_not_start : given.a_job_with_a_journaled_dispatch
{
    Result<int, RetryFailedStepsError> _result;

    async Task Because() => _result = await _job.RetryFailed();

    [Fact]
    void should_return_success_zero_without_retrying_an_unknown_outcome()
    {
        _result.AsT0.ShouldEqual(0);
        _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedWithFailures);
        _failed.Verify(_ => _.Retry(It.IsAny<GrainId>(), It.IsAny<int>()), Times.Never());
    }
}
