// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Moq;

using Catch = Cratis.Monads.Catch;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

public class and_the_job_failed_before_its_steps_started : given.the_job
{
    readonly Guid _failedExecution = Guid.NewGuid();
    Guid? _reopenedExecution;
    bool _readStorage;
    JobStepId _jobStepId;
    Mock<given.ISomeJobStep> _jobStep;
    Result<StartJobError> _restart;

    void Establish()
    {
        _jobStepId = Guid.Parse("1a1a1a1a-0000-0000-0000-000000000099");
        _jobStep = AddJobStep(_jobStepId);
        _jobStep.Setup(_ => _.Start(It.IsAny<GrainId>())).ReturnsAsync(Result<StartJobStepError>.Failed(StartJobStepError.Completed));
        _jobStepStorage.CountForJob(Arg.Any<JobId>(), Arg.Any<JobStepStatus[]>()).Returns(Task.FromResult(Cratis.Monads.Catch<int>.Success(1)));
        var orphan = StoredJobStep(JobStepId.New());
        orphan.ExecutionStamp = Guid.NewGuid();
        orphan.Status = JobStepStatus.Failed;
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.Request = new given.SomeRequest();
        _job.CurrentState.ExecutionId = _failedExecution;
        _jobStorage.GetJob(_jobId).Returns(_ =>
        {
            _readStorage = true;
            return Task.FromResult(Catch.Success<JobState, JobStorageError>(new JobState { Status = JobStatus.Failed, ExecutionId = _failedExecution }));
        });
        _jobStorage.TryReopenFailed(_jobId, _failedExecution, Arg.Any<given.SomeJobState>()).Returns(call =>
        {
            _reopenedExecution = call.Arg<given.SomeJobState>().ExecutionId;
            return Task.FromResult(Catch.Success(_readStorage));
        });
    }

    async Task Because() => _restart = await _job.Restart();

    [Fact] void should_accept_the_restart() => _restart.IsSuccess.ShouldBeTrue();
    [Fact] void should_leave_the_failed_status() => _job.CurrentState.Status.ShouldNotEqual(JobStatus.Failed);
    [Fact] void should_start_a_new_execution() => (_reopenedExecution is not null && _reopenedExecution != _failedExecution).ShouldBeTrue();
    [Fact] void should_start_the_step() => _jobStep.Verify(_ => _.Start(It.IsAny<GrainId>()), Times.Once);
}
