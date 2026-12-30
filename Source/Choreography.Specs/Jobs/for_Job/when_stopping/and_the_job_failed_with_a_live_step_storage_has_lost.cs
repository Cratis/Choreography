// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Job.when_stopping;

public class and_the_job_failed_with_a_live_step_storage_has_lost : given.a_running_job_with_two_steps
{
    Result<StopJobError> _result;

    void Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        DrainsAs(_first, _firstId, JobStepStatus.Stopped, Stopped);
        DoesNotDrain(_second);
        _storedJobStepStates.Remove(StoredJobStep(_secondId));
    }

    async Task Because() => _result = await _job.Stop();

    [Fact] void should_not_claim_to_be_stopped() => (_result.TryGetError(out var refusal) ? refusal : StopJobError.JobIsNotRunning).ShouldEqual(StopJobError.Unknown);
}
