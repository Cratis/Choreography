// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_JobStep.when_draining;

public class and_the_success_journal_is_retrying : given.a_job_step_left_scheduled_by_a_dead_process
{
    readonly Guid _execution = Guid.NewGuid();
    readonly IJobStepDispatchStorage _journal = new JobStepDispatchStorage();
    readonly TaskCompletionSource _writeFailed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    volatile bool _journalAvailable;
    JobStepDrainResult _drained;
    bool _successPersistedWhileUnavailable;

    protected override JobsOptions CreateOptions() => new()
    {
        StepStopTimeout = StopTimeout,
        StepDeliveryRetryDelay = TimeSpan.FromMilliseconds(10),
        MaxStepDeliveryRetryDelay = TimeSpan.FromMilliseconds(10)
    };

    async Task Establish()
    {
        _persistedState.Status = JobStepStatus.Unknown;
        var store = Substitute.For<IJobStepDispatchStorage>();
        store.ReadStep(_jobId, _execution, _jobStepId).Returns(_ => _journal.ReadStep(_jobId, _execution, _jobStepId));
        store.RecordOutcome(_jobId, _execution, _jobStepId, 1, JobStepDispatchOutcome.Succeeded, Arg.Any<string>()).Returns(call =>
        {
            if (_journalAvailable)
            {
                return _journal.RecordOutcome(_jobId, _execution, _jobStepId, 1, JobStepDispatchOutcome.Succeeded, call.Arg<string>());
            }
            _writeFailed.TrySetResult();
            return Task.FromResult<Catch<bool>>(new TimeoutException("Journal write failed before persisting"));
        });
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
        using (new JobStepDispatchIdentity(_execution, 1).Carry())
        {
            (await _jobStep.Start(GrainId.Create("job", _jobId.ToString()))).IsSuccess.ShouldBeTrue();
        }
        await _writeFailed.Task.WaitAsync(TimeSpan.FromSeconds(5));

        _drained = await _jobStep.Drain(1, TimeSpan.FromMilliseconds(100)).WaitAsync(TimeSpan.FromSeconds(5));

        _successPersistedWhileUnavailable = _storage.Persisted.Any(state => state.Status == JobStepStatus.CompletedSuccessfully);
        _journalAvailable = true;
        await _jobStep.OutcomeDelivery.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    async Task should_keep_the_step_until_its_success_is_journaled()
    {
        _drained.Drained.ShouldBeFalse();
        _successPersistedWhileUnavailable.ShouldBeFalse();
        var record = (await _journal.ReadStep(_jobId, _execution, _jobStepId)).AsT0!;
        record.Outcome.ShouldEqual(JobStepDispatchOutcome.Succeeded);
    }

    void Destroy()
    {
        _journalAvailable = true;
        _jobStep.Dispose();
    }
}
