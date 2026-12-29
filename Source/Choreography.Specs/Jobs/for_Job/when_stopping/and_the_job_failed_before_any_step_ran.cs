// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Job.when_stopping;

public class and_the_job_failed_before_any_step_ran : given.the_job
{
    Result<StopJobError> _result;

    void Establish() => _job.CurrentState.Status = JobStatus.Failed;

    async Task Because() => _result = await _job.Stop();

    [Fact] void should_say_that_the_job_is_not_running() => (_result.TryGetError(out var refusal) ? refusal : StopJobError.Unknown).ShouldEqual(StopJobError.JobIsNotRunning);
    [Fact] void should_stay_failed() => _job.CurrentState.Status.ShouldEqual(JobStatus.Failed);
}
