// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_no_step_is_left_but_one_has_no_success_marker : given.a_running_job_with_success_evidence
{
    async Task Establish()
    {
        await RecordSuccessFor(0);
        CountStepsInStorage();
    }

    Task Because() => _job.RunWatchdog();

    [Fact] void should_leave_the_job_running() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
    [Fact] void should_not_finalize_it() => _job.AllStepsCompletedCount.ShouldEqual(0);
    [Fact] void should_count_only_the_step_with_a_marker() => _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(1);
}
