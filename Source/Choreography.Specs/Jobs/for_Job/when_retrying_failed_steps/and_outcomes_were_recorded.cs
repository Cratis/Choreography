// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_outcomes_were_recorded : given.a_job_that_completed_with_failures
{
    JobState _stored;

    void Establish()
    {
        _job.RetryFailedStepsAllowed = true;
        _job.CurrentState.Id = _jobId;
        _job.CurrentState.CompletedStepsCounted = [_succeededId, _failedId];
    }

    async Task Because()
    {
        using var storage = new JobStorage(_jobTypes);
        await storage.Save(_jobId, _job.CurrentState);
        _jobStorage.TryReopen(_jobId, Arg.Any<Guid?>(), JobStatus.CompletedWithFailures, Arg.Any<for_Job.given.SomeJobState>())
            .Returns(call => storage.TryReopen(_jobId, call.ArgAt<Guid?>(1), JobStatus.CompletedWithFailures, call.ArgAt<for_Job.given.SomeJobState>(3)));
        await _job.RetryFailed();
        _stored = (await storage.GetJob(_jobId)).AsT0;
    }

    [Fact] void should_keep_the_successful_outcome() => _job.CurrentState.CompletedStepsCounted.ShouldContainOnly(_succeededId);
    [Fact] void should_save_the_uncounted_failure_with_the_reopening() => _stored.CompletedStepsCounted.ShouldContainOnly(_succeededId);
    [Fact] void should_unaccount_the_failure() => _stored.Progress.FailedSteps.ShouldEqual(0);
}
