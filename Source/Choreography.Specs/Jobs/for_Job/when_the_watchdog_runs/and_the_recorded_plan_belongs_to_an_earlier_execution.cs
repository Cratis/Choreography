// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_the_recorded_plan_belongs_to_an_earlier_execution : given.a_running_job_with_success_evidence
{
    void Establish()
    {
        _job.CurrentState.SuccessEvidenceExecutionId = Guid.NewGuid();
        CountStepsInStorage();
    }

    Task Because() => _job.RunWatchdog();

    [Fact] void should_finalize_the_job_as_successful_by_inference() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
}
