// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

using Catch = Cratis.Monads.Catch;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

public class and_the_failed_execution_was_removed : given.the_job
{
    readonly Guid _failedExecution = Guid.NewGuid();
    Result<StartJobError> _result;

    void Establish()
    {
        _jobStepStorage.CountForJob(Arg.Any<JobId>(), Arg.Any<JobStepStatus[]>()).Returns(Task.FromResult(Cratis.Monads.Catch<int>.Success(0)));
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.Request = new given.SomeRequest();
        _job.CurrentState.ExecutionId = _failedExecution;
        _jobStorage.GetJob(_jobId).Returns(Task.FromResult(Catch.Success<JobState, JobStorageError>(
            new JobState { Status = JobStatus.Failed, ExecutionId = _failedExecution })));
        _jobStorage.TryReopenFailed(_jobId, _failedExecution, Arg.Any<given.SomeJobState>())
            .Returns(Task.FromResult(Catch.Success(false)));
    }

    async Task Because() => _result = await _job.Restart();

    [Fact] void should_report_the_restart_conflict() => _result.AsT1.ShouldEqual(StartJobError.RestartConflict);
    [Fact] void should_keep_the_failed_execution() => (_job.CurrentState.Status, _job.CurrentState.ExecutionId).ShouldEqual((JobStatus.Failed, (Guid?)_failedExecution));
    [Fact] void should_not_recreate_the_job() => _job.WriteAttempts.ShouldEqual(0);
}
