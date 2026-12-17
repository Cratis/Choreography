// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_JobStep.when_delivering;

public class and_the_first_journal_outcome_write_fails : given.a_step_that_retries_delivery_without_waiting
{
    readonly Guid _execution = Guid.NewGuid();
    readonly IJobStepDispatchStorage _journal = new JobStepDispatchStorage();

    async Task Establish()
    {
        _persistedState.Status = JobStepStatus.Unknown;
        var store = Substitute.For<IJobStepDispatchStorage>();
        store.ReadStep(_jobId, _execution, _jobStepId).Returns(_ => _journal.ReadStep(_jobId, _execution, _jobStepId));
        var writes = 0;
        store.RecordOutcome(_jobId, _execution, _jobStepId, 1, JobStepDispatchOutcome.Succeeded, Arg.Any<string>()).Returns(call => ++writes == 1
            ? Task.FromResult<Catch<bool>>(new TimeoutException("Journal write failed before persisting"))
            : _journal.RecordOutcome(_jobId, _execution, _jobStepId, 1, JobStepDispatchOutcome.Succeeded, call.Arg<string>()));
        var storage = Substitute.For<IJobsStorage>();
        storage.GetFor("event-store", "namespace").Returns(new JobsStorage(Substitute.For<IJobStorage>(), Substitute.For<IJobStepStorage>()) { StepDispatch = store });
        _silo.ServiceProvider.AddService(storage);
        _silo.ServiceProvider.AddService(Serialization.CratisJsonSerializer.CreateSerializerOptions());
        using (JobExecutionStamp.Carry(_execution))
        {
            (await _jobStep.Prepare(new for_JobStep.given.SomeRequest(), JobStepStage.First)).IsSuccess.ShouldBeTrue();
        }
        (await _journal.SetActiveExecution(_jobId, _execution)).AsT0.ShouldBeTrue();
        (await _journal.RecordDispatch(_jobId, _execution, _jobStepId, 1)).AsT0.ShouldBeTrue();
        (await _journal.RecordConfirmed(_jobId, _execution, _jobStepId, 1)).RethrowError();
        _jobStep.ReportedJob.OnStepSucceeded(Arg.Any<JobStepId>(), Arg.Any<JobStepResult>()).Returns(Result<JobError>.Success());
    }

    async Task Because()
    {
        using var dispatch = new JobStepDispatchIdentity(_execution, 1).Carry();
        await RunToDelivery();
    }

    [Fact]
    async Task should_persist_the_outcome_and_notify_the_job_after_a_transient_journal_failure()
    {
        var record = (await _journal.ReadStep(_jobId, _execution, _jobStepId)).AsT0;
        record!.Outcome.ShouldEqual(JobStepDispatchOutcome.Succeeded);
        await _jobStep.ReportedJob.Received(1).OnStepSucceeded(_jobStepId, Arg.Any<JobStepResult>());
    }
}
