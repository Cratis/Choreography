// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_the_silo_support_cannot_be_told_while_a_marker_is_missing : given.a_running_job_whose_success_evidence_support_can_be_lost
{
    async Task Establish()
    {
        await RecordSuccessFor(0);
        CountStepsInStorage();
        _unknown = true;
    }

    async Task Because()
    {
        await _job.RunWatchdog();
        await _job.RunWatchdog();
    }

    [Fact] void should_not_count_the_missing_step_as_successful() => _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(1);
    [Fact] void should_defer_finalization() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
}
