// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming;

public class and_startup_replays_an_uncheckpointed_failure : given.a_job_with_a_durable_plan
{
    readonly IJobStepDispatchStorage _journal = new JobStepDispatchStorage();

    protected override IJobStepDispatchStorage CreateDispatchStore() => _journal;

    async Task Establish()
    {
        _job.StepsToPrepare.RemoveAll(step => step.Id == _laterId);
        await _job.Start(new());
        await ActivateFrom(JobStatus.StartingSteps);
        _job.CurrentState.UsesStepDispatchJournal = true;
        var execution = _job.CurrentState.ExecutionId!.Value;
        StoredJobStep(_firstId).Status = JobStepStatus.CompletedWithFailure;
        StoredJobStep(_secondId).Status = JobStepStatus.Running;
        CountStepsInStorage((JobStepStatus.CompletedWithFailure, 1), (JobStepStatus.Running, 1));
        (await _journal.SetActiveExecution(_jobId, execution)).AsT0.ShouldBeTrue();
        (await _journal.RecordDispatch(_jobId, execution, _firstId, 1)).AsT0.ShouldBeTrue();
        (await _journal.RecordOutcome(_jobId, execution, _firstId, 1, JobStepDispatchOutcome.Failed, null)).AsT0.ShouldBeTrue();
        (await _journal.RecordDispatch(_jobId, execution, _secondId, 1)).AsT0.ShouldBeTrue();
        (await _journal.RecordConfirmed(_jobId, execution, _secondId, 1)).RethrowError();
    }

    async Task Because()
    {
        _result = await _job.Resume();
        await _job.RunWatchdog();
    }

    [Fact]
    async Task should_count_an_uncheckpointed_startup_failure_once_while_another_step_is_live()
    {
        _result.IsSuccess.ShouldBeTrue();
        _job.CurrentState.Progress.FailedSteps.ShouldEqual(1);
        _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
        var record = (await _journal.ReadStep(_jobId, _job.CurrentState.ExecutionId!.Value, _firstId)).AsT0;
        record!.Counted.ShouldBeTrue();
    }
}
