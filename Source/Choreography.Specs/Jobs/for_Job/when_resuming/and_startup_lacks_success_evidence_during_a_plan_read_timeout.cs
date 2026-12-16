// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming;

public class and_startup_lacks_success_evidence_during_a_plan_read_timeout : given.a_job_with_a_plan_store
{
    Result<ResumeJobSuccess, ResumeJobError> _firstResume;

    protected override IJobStepEvidenceStorage CreateEvidenceStore() => new JobStepEvidenceStorage();

    async Task Establish()
    {
        await _job.Start(new());
        var live = _job.CurrentState;
        var starting = _job.WrittenStates.Last(state => state.Status is JobStatus.StartingSteps);
        starting.ExecutionId = live.ExecutionId;
        starting.SuccessEvidenceExecutionId = live.SuccessEvidenceExecutionId;
        starting.PlannedSteps = live.PlannedSteps;
        starting.Progress.SuccessfulSteps = starting.Progress.TotalSteps;
        foreach (var stage in starting.Progress.Stages)
        {
            stage.SuccessfulSteps = stage.TotalSteps;
        }
        _storedJobStepStates.Clear();
        await ActivateFrom(starting);
        _planReadFails = true;
    }

    async Task Because()
    {
        _firstResume = await _job.Resume();
        _planReadFails = false;
        _result = await _job.Resume();
    }

    [Fact] void should_report_deferral_during_the_timeout() => _firstResume.AsT1.AsT0.ShouldEqual(CannotResumeJobError.JobCannotBeResumed);
    [Fact] void should_not_finalize_without_evidence_after_the_timeout() => _job.CurrentState.Status.ShouldEqual(JobStatus.StartingSteps);
}
