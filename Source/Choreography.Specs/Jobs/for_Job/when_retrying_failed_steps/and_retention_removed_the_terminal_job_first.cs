// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_retention_removed_the_terminal_job_first : given.a_job_that_completed_with_failures
{
    Result<int, RetryFailedStepsError> _result;

    void Establish()
    {
        _job.RetryFailedStepsAllowed = true;
        _jobStorage.TryReopen(Arg.Any<JobId>(), Arg.Any<Guid?>(), JobStatus.CompletedWithFailures, Arg.Any<for_Job.given.SomeJobState>())
            .Returns(Task.FromResult<Catch<bool>>(false));
    }

    async Task Because() => _result = await _job.RetryFailed();

    [Fact] void should_say_it_could_not_persist() => (_result.TryGetError(out var error) ? error : RetryFailedStepsError.Unknown).ShouldEqual(RetryFailedStepsError.CouldNotPersist);
    [Fact] void should_not_run_the_step_again() => _failed.Verify(_ => _.Retry(It.IsAny<GrainId>(), It.IsAny<int>()), Times.Never);
}
