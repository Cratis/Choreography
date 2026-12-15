// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_cleaning_up_terminal_jobs;

public class with_orphaned_steps : given.the_manager
{
    readonly JobId _deleted = JobId.New();
    readonly JobId _reused = JobId.New();
    readonly JobId _legacy = JobId.New();
    readonly Guid _orphan = Guid.NewGuid();
    readonly Guid _current = Guid.NewGuid();

    void Establish()
    {
        _storedJobs.Add(new() { Id = _reused, ExecutionId = _current, Status = JobStatus.Running });
        _storedJobs.Add(new() { Id = _legacy, Status = JobStatus.Running });
        _jobStepStorage.GetJobIdsWithSteps().Returns(Task.FromResult(Catch.Success<IReadOnlyCollection<JobId>>([_deleted, _reused, _legacy])));
        _jobStepStorage.GetForJob(_deleted).Returns(Steps(_orphan, _orphan, null));
        _jobStepStorage.GetForJob(_reused).Returns(Steps(_orphan, _current, null));
        _jobStepStorage.GetForJob(_legacy).Returns(Steps(_orphan, null));
        _jobStepStorage.RemoveAllForJob(_deleted, _orphan).Returns(
            Task.FromResult<Catch>(new InvalidOperationException()), Task.FromResult(Catch.Success()));
    }

    async Task Because()
    {
        await _manager.CleanupDeadJobs();
        await _manager.CleanupDeadJobs();
    }

    [Fact] void should_retry_the_delete_for_a_missing_job() => _jobStepStorage.Received(2).RemoveAllForJob(_deleted, _orphan);
    [Fact] void should_remove_steps_from_the_previous_execution() => _jobStepStorage.Received().RemoveAllForJob(_reused, _orphan);
    [Fact] void should_keep_steps_for_the_current_execution() => _jobStepStorage.DidNotReceive().RemoveAllForJob(_reused, _current);
    [Fact] void should_not_delete_steps_unconditionally() => _jobStepStorage.DidNotReceive().RemoveAllForJob(Arg.Any<JobId>());
    [Fact] void should_keep_steps_if_a_live_job_has_no_stamp_to_compare() => _jobStepStorage.DidNotReceive().RemoveAllForJob(_legacy, Arg.Any<Guid>());

    static Task<Catch<IImmutableList<JobStepState>>> Steps(params Guid?[] stamps) =>
        Task.FromResult(Catch.Success<IImmutableList<JobStepState>>([.. stamps.Select(stamp => new JobStepState { ExecutionStamp = stamp })]));
}
