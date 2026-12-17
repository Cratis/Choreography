// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.for_JobStep.given;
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
    public Task should_remove_the_completed_job_but_leave_steps_when_the_execution_is_unstamped() =>
        RemoveOnlyStepsOwnedByTheCompletedExecution(JobStatus.CompletedSuccessfully, false);

    static async Task RemoveOnlyStepsOwnedByTheCompletedExecution(JobStatus status, bool has_execution_stamp)
    {
        var key = new JobKey("scope", "namespace");
        var jobId = JobId.New();
        var grainId = GrainId.Create(GrainType.Create("job"), GrainIdKeyExtensions.CreateGuidKey(jobId, key));
        var executionId = Guid.NewGuid();
        var earlierExecution = Guid.NewGuid();
        var incarnation = Guid.NewGuid();
        var completed = new JobState
        {
            Id = jobId,
            Status = status,
            ExecutionId = has_execution_stamp ? executionId : null,
            StoredStepPlanIncarnation = incarnation,
            HasStoredStepPlan = true
        };
        var storage = new InMemoryJobsStorage(Substitute.For<IJobTypes>());
        var jobs = storage.GetFor(key.Scope, key.Namespace);
        var grainState = Substitute.For<IGrainState<JobState>>();
        grainState.State.Returns(completed);

        (await jobs.StepPlans!.Save(jobId, incarnation, [new(JobStepId.New(), new JobStepType("step"), new(0), "type", "{}")])).IsSuccess.ShouldBeTrue();
        (await jobs.Jobs.Save(jobId, completed)).IsSuccess.ShouldBeTrue();
        await SaveStep(jobs.JobSteps, jobId, executionId, JobStepStatus.Running);
        await SaveStep(jobs.JobSteps, jobId, executionId, JobStepStatus.Failed);
        await SaveStep(jobs.JobSteps, jobId, earlierExecution, JobStepStatus.Failed);
        await SaveStep(jobs.JobSteps, jobId, null, JobStepStatus.Failed);

        await new JobGrainStorageProvider(storage).ClearStateAsync("state", grainId, grainState);

        (await jobs.Jobs.GetJob(jobId)).AsT1.ShouldEqual(JobStorageError.NotFound);
        (await jobs.StepPlans.GetForJob(jobId, incarnation)).AsT0.ShouldBeEmpty();
        var remaining = (await jobs.JobSteps.GetForJob(jobId)).AsT0;
        remaining.Count.ShouldEqual(has_execution_stamp ? 2 : 4);
        remaining.Select(step => step.ExecutionStamp).Distinct().ShouldContainOnly(has_execution_stamp ? [earlierExecution, null] : [executionId, earlierExecution, null]);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task should_keep_the_row_and_plan_when_the_conditional_delete_does_not_remove_it(bool supports_stamped_removal, bool has_execution_stamp)
    {
        var key = new JobKey("scope", "namespace");
        var jobId = JobId.New();
        var grainId = GrainId.Create(GrainType.Create("job"), GrainIdKeyExtensions.CreateGuidKey(jobId, key));
        var incarnation = Guid.NewGuid();
        var completed = new JobState
        {
            Id = jobId,
            Status = JobStatus.CompletedSuccessfully,
            ExecutionId = has_execution_stamp ? Guid.NewGuid() : null,
            StoredStepPlanIncarnation = incarnation,
            HasStoredStepPlan = true
        };
        var stored = new JobState
        {
            Id = jobId,
            Status = completed.Status,
            ExecutionId = supports_stamped_removal ? Guid.NewGuid() : completed.ExecutionId,
            StoredStepPlanIncarnation = incarnation,
            HasStoredStepPlan = true
        };
        var grainState = Substitute.For<IGrainState<JobState>>();
        grainState.State.Returns(completed);
        var builtIn = new InMemoryJobsStorage(Substitute.For<IJobTypes>()).GetFor(key.Scope, key.Namespace);
        var plan = new PlannedJobStep(JobStepId.New(), new JobStepType("step"), new(0), "type", "{}");
        (await builtIn.StepPlans!.Save(jobId, incarnation, [plan])).IsSuccess.ShouldBeTrue();
        (await builtIn.Jobs.Save(jobId, stored)).IsSuccess.ShouldBeTrue();
        var storage = Substitute.For<IJobsStorage>();
        var jobs = supports_stamped_removal ? builtIn.Jobs : new job_storage_without_metadata(builtIn.Jobs);
        storage.GetFor(key.Scope, key.Namespace).Returns(new JobsStorage(jobs, builtIn.JobSteps) { StepPlans = builtIn.StepPlans });

        var error = await Record.ExceptionAsync(() => new JobGrainStorageProvider(storage).ClearStateAsync("state", grainId, grainState));

        (await builtIn.Jobs.GetJob(jobId)).AsT0.ExecutionId.ShouldEqual(stored.ExecutionId);
        (await builtIn.StepPlans.GetForJob(jobId, incarnation)).AsT0.ShouldEqual<PlannedJobStep>([plan]);
        var clearError = Assert.IsType<JobGrainStorageProviderError>(error, exactMatch: false);
        if (!supports_stamped_removal)
        {
            clearError.InnerException.ShouldBeOfExactType<NotSupportedException>();
        }
    }

    static async Task SaveStep(IJobStepStorage steps, JobId jobId, Guid? executionId, JobStepStatus status)
    {
        var stepId = JobStepId.New();
        var step = new JobStepState { Id = new(jobId, stepId), ExecutionStamp = executionId, Status = status };
        (await steps.Save(jobId, stepId, step)).IsSuccess.ShouldBeTrue();
    }
}
