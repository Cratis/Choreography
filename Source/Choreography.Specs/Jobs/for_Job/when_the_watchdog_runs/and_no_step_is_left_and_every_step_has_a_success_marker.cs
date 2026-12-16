// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_no_step_is_left_and_every_step_has_a_success_marker : given.a_running_job_with_success_evidence
{
    async Task Establish()
    {
        await RecordSuccessFor(0);
        await RecordSuccessFor(1);
        CountStepsInStorage();
    }

    Task Because() => _job.RunWatchdog();

    [Fact] void should_finalize_the_job_as_successful() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
    [Fact] void should_count_every_step_as_succeeded() => _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(2);
}
