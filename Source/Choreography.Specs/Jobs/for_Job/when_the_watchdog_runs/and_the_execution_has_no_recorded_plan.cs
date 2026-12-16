// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_the_execution_has_no_recorded_plan : given.a_running_job_started_while_an_older_silo_was_in_the_cluster
{
    void Establish() => CountStepsInStorage();

    Task Because() => _job.RunWatchdog();

    [Fact] void should_not_have_recorded_a_plan() => _job.CurrentState.SuccessEvidenceExecutionId.ShouldBeNull();
    [Fact] void should_finalize_the_job_as_successful_by_inference() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
    [Fact] void should_count_every_step_as_succeeded() => _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(2);
}
