// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Moq;

using Catch = Cratis.Monads.Catch;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

[PerFactSpecificationLifecycle]
public class and_the_replacement_acknowledgement_is_lost : given.the_job
{
    readonly Guid _failedExecution = Guid.NewGuid();
    Guid? _durableExecution;

    [Fact]
    public Task should_start_the_durable_execution_when_the_write_reports_failure() => StartTheDurableExecution(false);

    [Fact]
    public Task should_start_the_durable_execution_when_the_write_reports_an_exception() => StartTheDurableExecution(true);

    async Task StartTheDurableExecution(bool write_reports_an_exception)
    {
        var step = AddJobStep(JobStepId.New());
        step.Setup(_ => _.Start(It.IsAny<GrainId>())).ReturnsAsync(Result<StartJobStepError>.Failed(StartJobStepError.Completed));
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
            if (write_reports_an_exception)
            {
                return Task.FromResult<Catch<bool>>(new TimeoutException("The write was committed but its acknowledgement was lost"));
            }

            return Task.FromResult<Catch<bool>>(Catch.Success(false));
        });

        var result = await _job.Restart();

        result.IsSuccess.ShouldBeTrue();
        (_job.CurrentState.ExecutionId, _job.CurrentState.ExecutionId == _failedExecution).ShouldEqual((_durableExecution, false));
        step.Verify(_ => _.Start(It.IsAny<GrainId>()), Times.Once);
    }
}
