// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming;

public class and_a_running_jobs_success_evidence_is_incomplete : given.a_running_job_with_success_evidence
{
    Result<ResumeJobSuccess, ResumeJobError> _result;

    async Task Establish()
    {
        await RecordSuccessFor(0);
        _job.CurrentState.Progress.SuccessfulSteps = NumberOfSteps;
    }

    async Task Because() => _result = await _job.Resume();

    [Fact] void should_report_deferral() => _result.AsT1.AsT0.ShouldEqual(CannotResumeJobError.JobCannotBeResumed);
    [Fact] void should_keep_the_job_running() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
}
