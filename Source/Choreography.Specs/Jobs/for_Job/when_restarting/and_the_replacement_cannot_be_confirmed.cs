// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Moq;

using Catch = Cratis.Monads.Catch;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

public class and_the_replacement_cannot_be_confirmed : given.the_job
{
    readonly Guid _failedExecution = Guid.NewGuid();
    Result<StartJobError> _result;

    void Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.Request = new given.SomeRequest();
        _job.CurrentState.ExecutionId = _failedExecution;
        _jobStorage.GetJob(_jobId).Returns(
            Task.FromResult(Catch.Success<JobState, JobStorageError>(new JobState { Status = JobStatus.Failed, ExecutionId = _failedExecution })),
            Task.FromResult<Catch<JobState, JobStorageError>>(new TimeoutException("Cannot read the durable execution")));
        _jobStorage.TryReopenFailed(_jobId, _failedExecution, Arg.Any<given.SomeJobState>())
            .Returns(Task.FromResult(Catch.Success(false)));
    }

    async Task Because() => _result = await _job.Restart();

    [Fact] void should_report_an_unknown_restart_outcome() => _result.AsT1.ShouldEqual(StartJobError.Unknown);
    [Fact] void should_retire_the_uncertain_activation() => _silo.GrainRuntime.Mock.Verify(runtime => runtime.DeactivateOnIdle(It.IsAny<IGrainContext>()), Times.Once);
}
