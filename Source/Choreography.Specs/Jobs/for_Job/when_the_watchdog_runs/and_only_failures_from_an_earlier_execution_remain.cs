// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_only_failures_from_an_earlier_execution_remain : given.a_running_job_with_steps
{
    void Establish()
    {
        _storedJobStepStates.Clear();
        var orphan = StoredJobStep(JobStepId.New());
        orphan.ExecutionStamp = Guid.NewGuid();
        orphan.Status = JobStepStatus.Failed;
        CountStepsInStorage((JobStepStatus.Failed, 1));
    }

    Task Because() => _job.RunWatchdog();

    [Fact] void should_complete_the_current_execution_successfully() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
}
