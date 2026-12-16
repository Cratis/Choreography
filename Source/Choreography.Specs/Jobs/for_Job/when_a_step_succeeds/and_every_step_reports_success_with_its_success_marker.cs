// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_a_step_succeeds;

public class and_every_step_reports_success_with_its_success_marker : given.a_running_job_with_success_evidence
{
    async Task Establish()
    {
        await RecordSuccessFor(0);
        await RecordSuccessFor(1);
        await Succeed(0);
    }

    Task Because() => Succeed(1);

    [Fact] void should_finalize_the_job_as_successful() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
}
