// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_failures_of_an_earlier_execution_remain : given.a_running_job_with_steps
{
    void Establish()
    {
        var current = Guid.NewGuid();
        _job.CurrentState.ExecutionId = current;
        CountStepsInStorage((JobStepStatus.CompletedWithFailure, 1));
        _countingStepStorage.CountsByExecution[current] = new Dictionary<JobStepStatus, int>();
    }

    Task Because() => _job.RunWatchdog();

    [Fact] void should_finalize_the_job_successfully() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
    [Fact] void should_count_no_failure() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);
}
