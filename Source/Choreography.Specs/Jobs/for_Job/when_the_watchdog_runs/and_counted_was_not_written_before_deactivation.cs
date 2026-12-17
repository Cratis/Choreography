// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Orleans.TestKit;

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_counted_was_not_written_before_deactivation : given.the_job
{
    readonly IJobStepDispatchStorage _store = new JobStepDispatchStorage();
    readonly IJobStepDispatchStorage _faulting = Substitute.For<IJobStepDispatchStorage>();
    readonly Guid _execution = Guid.NewGuid();
    readonly JobStepId _stepId = JobStepId.New();
    given.SomeJob _reactivated;
    JobStepDispatchRecord _journal;
    bool _failedAfterStateWasDurable;

    protected override IJobStepDispatchStorage CreateDispatchStore() => _faulting;

    async Task Establish()
    {
        _job.CurrentState.ExecutionId = _execution;
        _job.CurrentState.UsesStepDispatchJournal = true;
        _job.CurrentState.Status = JobStatus.Running;
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.StartingSteps });
        _job.CurrentState.Progress.TotalSteps = 2;
        (await _store.SetActiveExecution(_jobId, _execution)).AsT0.ShouldBeTrue();
        (await _store.RecordDispatch(_jobId, _execution, _stepId, 1)).AsT0.ShouldBeTrue();
        (await _store.RecordOutcome(_jobId, _execution, _stepId, 1, JobStepDispatchOutcome.Succeeded, null)).AsT0.ShouldBeTrue();
        _faulting.SetActiveExecution(_jobId, _execution).Returns(_ => _store.SetActiveExecution(_jobId, _execution));
        _faulting.Read(_jobId, _execution).Returns(_ => _store.Read(_jobId, _execution));
        _faulting.RecordCounted(_jobId, _execution, _stepId, 1).Returns(_ =>
        {
            _failedAfterStateWasDurable = _job.WrittenStates.LastOrDefault()?.Progress.SuccessfulSteps == 1;
            return Task.FromResult<Catch<bool>>(new TimeoutException("The checkpoint was not written"));
        });
        CountStepsInStorage((JobStepStatus.Running, 1));
        await _job.RunWatchdog();
    }

    async Task Because()
    {
        var durable = _job.WrittenStates[^1];
        _faulting.RecordCounted(_jobId, _execution, _stepId, 1).Returns(_ => _store.RecordCounted(_jobId, _execution, _stepId, 1));
        var silo = new TestKitSilo();
        silo.AddService(_jobsStorage);
        silo.AddService(_jobTypes);
        silo.AddService(Microsoft.Extensions.Logging.Abstractions.NullLogger<IJob>.Instance);
        silo.AddService(Microsoft.Extensions.Logging.Abstractions.NullLogger<Orleans.Utilities.ObserverManager<JobStepId, IJobObserver>>.Instance);
        _reactivated = await silo.CreateGrainAsync<given.SomeJob>(_jobId, _jobKey);
        _reactivated.CurrentState.ExecutionId = durable.ExecutionId;
        _reactivated.CurrentState.UsesStepDispatchJournal = durable.UsesStepDispatchJournal;
        _reactivated.CurrentState.Status = durable.Status;
        _reactivated.CurrentState.StatusChanges = durable.StatusChanges;
        _reactivated.CurrentState.Progress = durable.Progress;
        _reactivated.CurrentState.CompletedStepsCounted = durable.CompletedStepsCounted;
        _reactivated.CurrentState.AppliedStepDispatches = durable.AppliedStepDispatches;
        await _reactivated.RunWatchdog();
        _journal = (await _store.ReadStep(_jobId, _execution, _stepId)).AsT0!;
    }

    [Fact]
    void should_checkpoint_without_counting_the_outcome_again()
    {
        _failedAfterStateWasDurable.ShouldBeTrue();
        _journal.Counted.ShouldBeTrue();
        _reactivated.CurrentState.Progress.SuccessfulSteps.ShouldEqual(1);
        _reactivated.CurrentState.Status.ShouldEqual(JobStatus.Running);
        _reactivated.HandledStepResults.ShouldBeEmpty();
    }
}
