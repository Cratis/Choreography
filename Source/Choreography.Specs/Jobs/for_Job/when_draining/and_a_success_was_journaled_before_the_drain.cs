// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_draining;

public class and_a_success_was_journaled_before_the_drain : given.a_job_with_a_durable_plan
{
    readonly IJobStepDispatchStorage _journal = new JobStepDispatchStorage();
    Guid _execution;

    protected override IJobStepDispatchStorage CreateDispatchStore() => _journal;

    async Task Establish()
    {
        _job.StepsToPrepare.RemoveAll(step => step.Id == _laterId);
        (await _job.Start(new())).IsSuccess.ShouldBeTrue();
        _execution = _job.CurrentState.ExecutionId!.Value;
        _job.CurrentState.UsesStepDispatchJournal = true;
        (await _journal.SetActiveExecution(_jobId, _execution)).AsT0.ShouldBeTrue();
        (await _journal.RecordDispatch(_jobId, _execution, _firstId, 1)).AsT0.ShouldBeTrue();
        (await _journal.RecordOutcome(_jobId, _execution, _firstId, 1, JobStepDispatchOutcome.Succeeded, null)).AsT0.ShouldBeTrue();
        DrainsAs(_first, _firstId, JobStepStatus.CompletedSuccessfully, JobStepResult.Succeeded());
        DrainsAs(_second, _secondId, JobStepStatus.Stopped, Stopped);
    }

    async Task Because()
    {
        (await _job.StopAndDrain(TimeSpan.FromSeconds(5))).ShouldEqual(JobDrainStatus.Drained);
        await ActivateFrom(_job.WrittenStates[^1]);
        _job.ShouldBeResumable = true;

        _result = await _job.Resume();
    }

    [Fact]
    async Task should_resume_the_other_step_without_counting_the_drained_success_again()
    {
        _result.IsSuccess.ShouldBeTrue();

        _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(1);
        _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
        _second.Verify(step => step.Start(It.IsAny<GrainId>()), Times.Once);
        var record = (await _journal.ReadStep(_jobId, _execution, _firstId)).AsT0!;
        record.Counted.ShouldBeTrue();
    }
}
