// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_a_step_succeeds;

public class and_the_last_step_reports_success_without_its_success_marker : given.a_running_job_with_success_evidence
{
    async Task Establish()
    {
        await RecordSuccessFor(0);
        await Succeed(0);
    }

    Task Because() => Succeed(1);

    [Fact] void should_leave_the_job_running() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
}
