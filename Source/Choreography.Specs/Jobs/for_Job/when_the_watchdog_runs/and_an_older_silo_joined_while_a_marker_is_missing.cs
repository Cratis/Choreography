// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_an_older_silo_joined_while_a_marker_is_missing : given.a_running_job_whose_success_evidence_support_can_be_lost
{
    async Task Establish()
    {
        await RecordSuccessFor(0);
        CountStepsInStorage();
        _supported = false;
    }

    async Task Because()
    {
        await _job.RunWatchdog();
        await _job.RunWatchdog();
    }

    [Fact] void should_give_up_the_evidence() => _job.CurrentState.SuccessEvidenceExecutionId.ShouldBeNull();
    [Fact] void should_not_leave_the_job_running_forever() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
}
