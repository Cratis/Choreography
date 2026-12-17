// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming;

public class and_a_cold_stopped_step_has_a_later_dispatch_attempt : given.a_job_with_a_durable_plan
{
    readonly IJobStepDispatchStorage _journal = new JobStepDispatchStorage();

    protected override IJobStepDispatchStorage CreateDispatchStore() => _journal;

    async Task Establish()
    {
        _job.StepsToPrepare.RemoveAll(step => step.Id != _firstId);
        await _job.Start(new());
        var durable = _job.CurrentState;
        durable.Status = JobStatus.Stopped;
        durable.Progress.StoppedSteps = 1;
        durable.UsesStepDispatchJournal = true;
        var execution = durable.ExecutionId!.Value;
        (await _journal.SetActiveExecution(_jobId, execution)).AsT0.ShouldBeTrue();
        (await _journal.RecordDispatch(_jobId, execution, _firstId, 2)).AsT0.ShouldBeTrue();
        (await _journal.RecordConfirmed(_jobId, execution, _firstId, 2)).RethrowError();
        StoredJobStep(_firstId).Status = JobStepStatus.Stopped;
        StoredJobStep(_firstId).Attempt = 2;
        CountStepsInStorage((JobStepStatus.Stopped, 1));
        await ActivateFrom(durable);
        _job.ShouldBeResumable = true;
        _first.Setup(step => step.Retry(It.IsAny<GrainId>(), 2)).ReturnsAsync(StartJobStepError.AlreadyStarted);
    }

    async Task Because() => _result = await _job.Resume();

    [Fact]
    void should_resume_the_existing_second_attempt_after_reactivation()
    {
        _result.IsSuccess.ShouldBeTrue();
        _first.Verify(step => step.Retry(It.IsAny<GrainId>(), 2), Times.Once);
        _first.Verify(step => step.Start(It.IsAny<GrainId>()), Times.Never);
    }
}
