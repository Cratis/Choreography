// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Moq;

using Catch = Cratis.Monads.Catch;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

public class and_the_retired_dispatch_records_survive : given.the_job
{
    readonly IJobStepDispatchStorage _journal = Substitute.For<IJobStepDispatchStorage>();
    readonly IJobStepDispatchStorage _store = new JobStepDispatchStorage();
    readonly Guid _retired = Guid.NewGuid();
    readonly JobStepId _step = JobStepId.New();
    bool _acceptedAtReplacement;
    Result<StartJobError> _restarted;

    protected override IJobStepDispatchStorage CreateDispatchStore() => _journal;

    async Task Establish()
    {
        (await _store.SetActiveExecution(_jobId, _retired)).AsT0.ShouldBeTrue();
        (await _store.RecordDispatch(_jobId, _retired, _step, 1)).AsT0.ShouldBeTrue();
        _journal.FenceExecution(_jobId, _retired).Returns(_ => _store.FenceExecution(_jobId, _retired));
        _journal.RemoveForExecution(_jobId, _retired).Returns(Task.FromResult<Catch>(new IOException("Cleanup unavailable")));
        _job.CurrentState.UsesStepDispatchJournal = true;
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.Request = new given.SomeRequest();
        _job.CurrentState.ExecutionId = _retired;
        _jobStorage.GetJob(_jobId).Returns(Task.FromResult(Catch.Success<JobState, JobStorageError>(new()
        {
            Status = JobStatus.Failed,
            ExecutionId = _retired
        })));
        _jobStorage.TryReopenFailed(_jobId, _retired, Arg.Any<given.SomeJobState>()).Returns(async _ =>
        {
            _acceptedAtReplacement = (await _store.RecordOutcome(_jobId, _retired, _step, 1, JobStepDispatchOutcome.Succeeded, null)).AsT0;
            return Catch.Success(true);
        });
        AddJobStep(JobStepId.New()).Setup(_ => _.Start(It.IsAny<GrainId>())).ReturnsAsync(StartJobStepError.AlreadyStarted);
    }

    async Task Because() => _restarted = await _job.Restart();

    [Fact]
    async Task should_fence_the_old_dispatch_before_persisting_the_replacement()
    {
        _restarted.IsSuccess.ShouldBeTrue();
        _acceptedAtReplacement.ShouldBeFalse();
        var retired = (await _store.ReadStep(_jobId, _retired, _step)).AsT0;
        retired.ShouldNotBeNull();
        retired.Outcome.ShouldBeNull();
    }
}
