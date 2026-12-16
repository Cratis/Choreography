// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Jobs.for_JobGrainStorageProvider;

public class when_automatically_clearing_a_completed_job : Specification
{
    [Fact]
    public Task should_remove_only_steps_owned_by_the_completed_execution_when_it_completed_successfully() =>
        RemoveOnlyStepsOwnedByTheCompletedExecution(JobStatus.CompletedSuccessfully, true);

    [Fact]
    public Task should_remove_only_steps_owned_by_the_completed_execution_when_it_completed_with_failures() =>
        RemoveOnlyStepsOwnedByTheCompletedExecution(JobStatus.CompletedWithFailures, true);

    [Fact]
    public Task should_remove_every_step_of_a_completed_job_without_an_execution_stamp() =>
        RemoveOnlyStepsOwnedByTheCompletedExecution(JobStatus.CompletedSuccessfully, false);

    static async Task RemoveOnlyStepsOwnedByTheCompletedExecution(JobStatus status, bool has_execution_stamp)
    {
        var key = new JobKey("scope", "namespace");
        var jobId = JobId.New();
        var grainId = GrainId.Create(GrainType.Create("job"), GrainIdKeyExtensions.CreateGuidKey(jobId, key));
        var executionId = Guid.NewGuid();
        var earlierExecution = Guid.NewGuid();
        var completed = new JobState { Id = jobId, Status = status, ExecutionId = has_execution_stamp ? executionId : null };
        var storage = new InMemoryJobsStorage(Substitute.For<IJobTypes>());
        var jobs = storage.GetFor(key.Scope, key.Namespace);
        var grainState = Substitute.For<IGrainState<JobState>>();
        grainState.State.Returns(completed);

        (await jobs.Jobs.Save(jobId, completed)).IsSuccess.ShouldBeTrue();
        await SaveStep(jobs.JobSteps, jobId, executionId, JobStepStatus.Running);
        await SaveStep(jobs.JobSteps, jobId, executionId, JobStepStatus.Failed);
        await SaveStep(jobs.JobSteps, jobId, earlierExecution, JobStepStatus.Failed);
        await SaveStep(jobs.JobSteps, jobId, null, JobStepStatus.Failed);

        await new JobGrainStorageProvider(storage).ClearStateAsync("state", grainId, grainState);

        (await jobs.Jobs.GetJob(jobId)).AsT1.ShouldEqual(JobStorageError.NotFound);
        var remaining = (await jobs.JobSteps.GetForJob(jobId)).AsT0;
        remaining.Count.ShouldEqual(has_execution_stamp ? 2 : 4);
        remaining.Select(step => step.ExecutionStamp).Distinct().ShouldContainOnly(has_execution_stamp ? [earlierExecution, null] : [executionId, earlierExecution, null]);
    }

    [Fact]
    public async Task should_keep_a_replacement_job_when_clearing_a_stale_completed_job()
    {
        var key = new JobKey("scope", "namespace");
        var jobId = JobId.New();
        var grainId = GrainId.Create(GrainType.Create("job"), GrainIdKeyExtensions.CreateGuidKey(jobId, key));
        var completed = new JobState { Id = jobId, Type = new("original"), Status = JobStatus.CompletedSuccessfully, ExecutionId = Guid.NewGuid() };
        var replacement = new JobState { Id = jobId, Type = new("replacement"), Status = JobStatus.CompletedSuccessfully, ExecutionId = Guid.NewGuid() };
        var storage = new InMemoryJobsStorage(Substitute.For<IJobTypes>());
        var jobs = storage.GetFor(key.Scope, key.Namespace).Jobs;
        var grainState = Substitute.For<IGrainState<JobState>>();
        grainState.State.Returns(completed);

        // Retention has removed the original row, but the original grain still holds its completed state.
        (await jobs.Save(jobId, replacement)).IsSuccess.ShouldBeTrue();

        await new JobGrainStorageProvider(storage).ClearStateAsync("state", grainId, grainState);

        (await jobs.GetJob(jobId)).AsT0.ExecutionId.ShouldEqual(replacement.ExecutionId);
    }

    static async Task SaveStep(IJobStepStorage steps, JobId jobId, Guid? executionId, JobStepStatus status)
    {
        var stepId = JobStepId.New();
        var step = new JobStepState { Id = new(jobId, stepId), ExecutionStamp = executionId, Status = status };
        (await steps.Save(jobId, stepId, step)).IsSuccess.ShouldBeTrue();
    }
}
