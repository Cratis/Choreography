// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_Job.given;

public class a_cold_job_with_a_step_in_retry_backoff : a_job_with_a_durable_plan
{
    protected readonly IJobStepDispatchStorage _journal = new JobStepDispatchStorage();
    protected Guid _execution;

    protected override IJobStepDispatchStorage CreateDispatchStore() => _journal;

    protected override JobsOptions CreateOptions() => new()
    {
        MaxStepAttempts = 2,
        StepRetryBackoff = TimeSpan.FromMinutes(5),
        MaxStepRetryBackoff = TimeSpan.FromMinutes(5)
    };

    async Task Establish()
    {
        _job.StepsToPrepare.RemoveAll(step => step.Id == _laterId);
        (await _job.Start(new())).IsSuccess.ShouldBeTrue();
        _execution = _job.CurrentState.ExecutionId!.Value;
        _job.CurrentState.UsesStepDispatchJournal = true;
        (await _journal.SetActiveExecution(_jobId, _execution)).AsT0.ShouldBeTrue();
        (await _journal.RecordDispatch(_jobId, _execution, _firstId, 1)).AsT0.ShouldBeTrue();
        (await _journal.RecordDispatch(_jobId, _execution, _secondId, 1)).AsT0.ShouldBeTrue();

        StoredJobStep(_firstId).Status = JobStepStatus.CompletedWithFailure;
        StoredJobStep(_secondId).Status = JobStepStatus.Running;
        (await _job.OnStepFailed(_firstId, JobStepResult.Failed("failed"))).IsSuccess.ShouldBeTrue();
        _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);

        await ActivateFrom(_job.WrittenStates[^1]);
        DrainsAs(_second, _secondId, JobStepStatus.Stopped, Stopped);
    }
}
