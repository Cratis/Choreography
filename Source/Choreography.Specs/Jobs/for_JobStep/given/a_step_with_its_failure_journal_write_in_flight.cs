// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_JobStep.given;

public class a_step_with_its_failure_journal_write_in_flight : a_job_step_left_scheduled_by_a_dead_process
{
    protected readonly TaskCompletionSource _allowJournalWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected readonly TaskCompletionSource<Result<JobError>> _parentReply = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource _writing = new(TaskCreationOptions.RunContinuationsAsynchronously);

    async Task Establish()
    {
        _persistedState.Status = JobStepStatus.Unknown;
        var execution = Guid.NewGuid();
        var journal = new JobStepDispatchStorage();
        (await journal.SetActiveExecution(_jobId, execution)).AsT0.ShouldBeTrue();
        (await journal.RecordDispatch(_jobId, execution, _jobStepId, 1)).AsT0.ShouldBeTrue();
        var store = Substitute.For<IJobStepDispatchStorage>();
        store.ReadStep(_jobId, execution, _jobStepId).Returns(_ => journal.ReadStep(_jobId, execution, _jobStepId));
        store.RecordOutcome(_jobId, execution, _jobStepId, 1, JobStepDispatchOutcome.Failed, Arg.Any<string>()).Returns(async call =>
        {
            _writing.TrySetResult();
            await _allowJournalWrite.Task;
            return await journal.RecordOutcome(_jobId, execution, _jobStepId, 1, JobStepDispatchOutcome.Failed, call.Arg<string>());
        });
        var storage = Substitute.For<IJobsStorage>();
        storage.GetFor("event-store", "namespace").Returns(new JobsStorage(Substitute.For<IJobStorage>(), Substitute.For<IJobStepStorage>()) { StepDispatch = store });
        _silo.ServiceProvider.AddService(storage);
        _silo.ServiceProvider.AddService(Serialization.CratisJsonSerializer.CreateSerializerOptions());
        using (JobExecutionStamp.Carry(execution))
        {
            (await _jobStep.Prepare(new SomeRequest(), JobStepStage.First)).IsSuccess.ShouldBeTrue();
        }
        _jobStep.ReportedJob.OnStepFailed(_jobStepId, Arg.Any<JobStepResult>()).Returns(_parentReply.Task);
        _jobStep.PerformedResult = JobStepResult.Failed(PerformJobStepError.Failed(["it broke"], string.Empty));
        using (new JobStepDispatchIdentity(execution, 1).Carry())
        {
            (await _jobStep.Start(GrainId.Create("job", _jobId.ToString()))).IsSuccess.ShouldBeTrue();
        }
        await _writing.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    async Task Destroy()
    {
        _allowJournalWrite.TrySetResult();
        _parentReply.TrySetResult(Result<JobError>.Success());
        await _jobStep.OutcomeDelivery.WaitAsync(TimeSpan.FromSeconds(5));
        _jobStep.Dispose();
    }
}
