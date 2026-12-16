// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

using Catch = Cratis.Monads.Catch;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

[PerFactSpecificationLifecycle]
public class and_step_storage_is_uncertain : given.the_job
{
    [Fact]
    public Task should_refuse_to_restart_when_reading_steps_reports_an_error() => RefuseToRestart(false);

    [Fact]
    public Task should_refuse_to_restart_when_reading_steps_throws() => RefuseToRestart(true);

    async Task RefuseToRestart(bool throws)
    {
        var executionId = Guid.NewGuid();
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.Request = new given.SomeRequest();
        _job.CurrentState.ExecutionId = executionId;
        _jobStorage.GetJob(_jobId).Returns(Task.FromResult(Catch.Success<JobState, JobStorageError>(new JobState
        {
            Status = JobStatus.Failed,
            ExecutionId = executionId
        })));
        var failure = new InvalidOperationException("storage is down");
        _jobStepStorage.GetForJob(_jobId, Arg.Any<JobStepStatus[]>()).Returns(_ => throws
            ? Task.FromException<Catch<IImmutableList<JobStepState>>>(failure)
            : Task.FromResult<Catch<IImmutableList<JobStepState>>>(failure));

        var restart = await _job.Restart();

        ((StartJobError)restart).ShouldEqual(StartJobError.Unknown);
        _job.CurrentState.Status.ShouldEqual(JobStatus.Failed);
        await _jobStorage.DidNotReceive().TryReopenFailed(_jobId, executionId, Arg.Any<given.SomeJobState>());
    }
}
