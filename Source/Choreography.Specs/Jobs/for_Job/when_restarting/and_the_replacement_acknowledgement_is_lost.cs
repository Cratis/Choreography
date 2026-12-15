// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Moq;

using Catch = Cratis.Monads.Catch;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

public class and_the_replacement_acknowledgement_is_lost : given.the_job
{
    readonly Guid _failedExecution = Guid.NewGuid();
    Guid? _durableExecution;
    Mock<given.ISomeJobStep> _step;
    Result<StartJobError> _result;

    void Establish()
    {
        _step = AddJobStep(JobStepId.New());
        _step.Setup(step => step.Start(It.IsAny<GrainId>())).ReturnsAsync(Result<StartJobStepError>.Failed(StartJobStepError.Completed));
        _jobStepStorage.CountForJob(Arg.Any<JobId>(), Arg.Any<JobStepStatus[]>()).Returns(Task.FromResult(Catch.Success(0)));
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.Request = new given.SomeRequest();
        _job.CurrentState.ExecutionId = _failedExecution;
        _durableExecution = _failedExecution;
        _jobStorage.GetJob(_jobId).Returns(_ => Task.FromResult(Catch.Success<JobState, JobStorageError>(new JobState
        {
            Status = _durableExecution == _failedExecution ? JobStatus.Failed : JobStatus.PreparingJob,
            ExecutionId = _durableExecution
        })));
        _jobStorage.TryReopenFailed(_jobId, _failedExecution, Arg.Any<given.SomeJobState>()).Returns(call =>
        {
            _durableExecution = call.Arg<given.SomeJobState>().ExecutionId;
            return Task.FromResult<Catch<bool>>(new TimeoutException("The write was committed but its acknowledgement was lost"));
        });
    }

    async Task Because() => _result = await _job.Restart();

    [Fact] void should_accept_the_restart() => _result.IsSuccess.ShouldBeTrue();
    [Fact] void should_keep_the_new_durable_execution() => (_job.CurrentState.ExecutionId, _job.CurrentState.ExecutionId == _failedExecution)
        .ShouldEqual((_durableExecution, false));
    [Fact] void should_start_the_steps_of_the_durable_execution() => _step.Verify(step => step.Start(It.IsAny<GrainId>()), Times.Once);
}
