// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Jobs.for_JobStep.given;
using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Catch = Cratis.Monads.Catch;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;
using JobStorageProxy = Cratis.Choreography.Jobs.for_JobsManager.given.the_manager.job_storage;
using StepStorageProxy = Cratis.Choreography.Jobs.for_JobsManager.given.the_manager.step_storage;

namespace Cratis.Choreography.Jobs.for_JobGrainStorageProvider;

public class when_automatically_clearing_a_completed_job : Specification
{
    [Fact]
    public Task should_remove_unstamped_steps_but_keep_a_replacement_executions_steps() =>
        RemoveOnlyStepsOwnedByTheCompletedExecution(JobStatus.CompletedSuccessfully, true);

    [Fact]
    public Task should_remove_stamped_and_unstamped_steps_when_the_job_completed_with_failures() =>
        RemoveOnlyStepsOwnedByTheCompletedExecution(JobStatus.CompletedWithFailures, true);

    [Fact]
    public Task should_remove_unstamped_steps_after_clearing_a_job_without_an_execution_id() =>
        RemoveOnlyStepsOwnedByTheCompletedExecution(JobStatus.CompletedSuccessfully, false);

    [Fact]
    public async Task should_keep_an_unstamped_replacement_step_written_after_the_row_is_removed()
    {
        var key = new JobKey("scope", "namespace");
        var jobId = JobId.New();
        var grainId = GrainId.Create(GrainType.Create("job"), GrainIdKeyExtensions.CreateGuidKey(jobId, key));
        var completed = new JobState { Id = jobId, Status = JobStatus.CompletedSuccessfully, ExecutionId = Guid.NewGuid() };
        var grainState = Substitute.For<IGrainState<JobState>>();
        grainState.State.Returns(completed);
        var builtIn = new InMemoryJobsStorage(Substitute.For<IJobTypes>()).GetFor(key.Scope, key.Namespace);
        (await builtIn.Jobs.Save(jobId, completed)).RethrowError();
        await SaveStep(builtIn.JobSteps, jobId, null, JobStepStatus.Failed);
        var replacement = new JobStepState { Id = new(jobId, JobStepId.New()), Status = JobStepStatus.Running };
        var jobs = Substitute.For<JobStorageProxy>();
        jobs.RemoveTerminal(jobId, completed.ExecutionId, null).Returns(async _ =>
        {
            var removed = await builtIn.Jobs.RemoveTerminal(jobId, completed.ExecutionId, null);
            removed.AsT0.ShouldBeTrue();
            (await builtIn.Jobs.Save(jobId, new JobState { Id = jobId, Status = JobStatus.Running, ExecutionId = Guid.NewGuid() })).RethrowError();
            (await builtIn.JobSteps.Save(jobId, replacement.Id.JobStepId, replacement)).RethrowError();
            return removed;
        });
        var storage = Substitute.For<IJobsStorage>();
        storage.GetFor(key.Scope, key.Namespace).Returns(builtIn with { Jobs = jobs });

        await new JobGrainStorageProvider(storage).ClearStateAsync("state", grainId, grainState);

        var remaining = Assert.Single((await builtIn.JobSteps.GetForJob(jobId)).AsT0);
        remaining.Id.ShouldEqual(replacement.Id);
    }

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
        await SaveEvidence(jobs.StepEvidence!, jobId, executionId);
        await SaveEvidence(jobs.StepEvidence!, jobId, earlierExecution);

        await new JobGrainStorageProvider(storage).ClearStateAsync("state", grainId, grainState);

        (await jobs.Jobs.GetJob(jobId)).AsT1.ShouldEqual(JobStorageError.NotFound);
        (await jobs.StepPlans.GetForJob(jobId, incarnation)).AsT0.ShouldBeEmpty();
        var remaining = (await jobs.JobSteps.GetForJob(jobId)).AsT0;
        remaining.Count.ShouldEqual(has_execution_stamp ? 1 : 3);
        remaining.Select(step => step.ExecutionStamp).Distinct().ShouldContainOnly(has_execution_stamp ? [earlierExecution] : [executionId, earlierExecution]);
        (await jobs.StepEvidence!.Count(jobId, executionId)).AsT0.Count.ShouldEqual(has_execution_stamp ? 0 : 1);
        (await jobs.StepEvidence.Count(jobId, earlierExecution)).AsT0.ShouldEqual<JobStepEvidenceCount>([new(JobStepStage.First, 1, 1)]);
    }

    [Fact]
    public Task should_keep_the_row_plan_steps_and_evidence_when_the_stamped_delete_misses_a_stamped_execution() => KeepTheRowPlanStepsAndEvidence(true, true);

    [Fact]
    public Task should_keep_the_row_plan_steps_and_evidence_when_the_stamped_delete_misses_an_unstamped_execution() => KeepTheRowPlanStepsAndEvidence(true, false);

    [Fact]
    public Task should_keep_the_row_plan_steps_and_evidence_when_stamped_removal_is_unsupported_for_a_stamped_execution() => KeepTheRowPlanStepsAndEvidence(false, true);

    [Fact]
    public Task should_keep_the_row_plan_steps_and_evidence_when_stamped_removal_is_unsupported_for_an_unstamped_execution() => KeepTheRowPlanStepsAndEvidence(false, false);

    static async Task KeepTheRowPlanStepsAndEvidence(bool supports_stamped_removal, bool has_execution_stamp)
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
        await SaveStep(builtIn.JobSteps, jobId, completed.ExecutionId, JobStepStatus.Failed);
        if (completed.ExecutionId is { } execution)
        {
            await SaveEvidence(builtIn.StepEvidence!, jobId, execution);
        }
        var storage = Substitute.For<IJobsStorage>();
        var jobs = supports_stamped_removal ? builtIn.Jobs : new job_storage_without_metadata(builtIn.Jobs);
        storage.GetFor(key.Scope, key.Namespace).Returns(builtIn with { Jobs = jobs });

        var error = await Record.ExceptionAsync(() => new JobGrainStorageProvider(storage).ClearStateAsync("state", grainId, grainState));

        (await builtIn.Jobs.GetJob(jobId)).AsT0.ExecutionId.ShouldEqual(stored.ExecutionId);
        (await builtIn.StepPlans.GetForJob(jobId, incarnation)).AsT0.ShouldEqual<PlannedJobStep>([plan]);
        if (completed.ExecutionId is { } stamped)
        {
            (await builtIn.StepEvidence!.Count(jobId, stamped)).AsT0.ShouldEqual<JobStepEvidenceCount>([new(JobStepStage.First, 1, 1)]);
        }
        var remaining = Assert.Single((await builtIn.JobSteps.GetForJob(jobId)).AsT0);
        remaining.Status.ShouldEqual(JobStepStatus.Failed);
        remaining.ExecutionStamp.ShouldEqual(completed.ExecutionId);
        var clearError = Assert.IsType<JobGrainStorageProviderError>(error, exactMatch: false);
        if (!supports_stamped_removal)
        {
            clearError.InnerException.ShouldBeOfExactType<NotSupportedException>();
        }
    }

    [Fact]
    public Task should_clear_the_job_and_continue_cleanup_when_removing_its_steps_fails() => ClearWhenStepCleanupFails(unstamped: false);

    [Fact]
    public Task should_clear_the_job_and_continue_cleanup_when_removing_unstamped_steps_fails() => ClearWhenStepCleanupFails(unstamped: true);

    [Fact]
    public Task should_skip_unstamped_cleanup_but_clear_the_job_when_capturing_unstamped_steps_fails() => ClearWhenStepCleanupFails(unstamped: true, fail_capture: true);

    static async Task ClearWhenStepCleanupFails(bool unstamped, bool fail_capture = false)
    {
        var key = new JobKey("scope", "namespace");
        var jobId = JobId.New();
        var executionId = Guid.NewGuid();
        var incarnation = Guid.NewGuid();
        var grainId = GrainId.Create(GrainType.Create("job"), GrainIdKeyExtensions.CreateGuidKey(jobId, key));
        var completed = new JobState
        {
            Id = jobId,
            Status = JobStatus.CompletedWithFailures,
            ExecutionId = executionId,
            StoredStepPlanIncarnation = incarnation,
            HasStoredStepPlan = true
        };
        var grainState = Substitute.For<IGrainState<JobState>>();
        grainState.State.Returns(completed);
        var builtIn = new InMemoryJobsStorage(Substitute.For<IJobTypes>()).GetFor(key.Scope, key.Namespace);
        (await builtIn.Jobs.Save(jobId, completed)).IsSuccess.ShouldBeTrue();
        (await builtIn.StepPlans!.Save(jobId, incarnation, [new(JobStepId.New(), new JobStepType("step"), new(0), "type", "{}")])).RethrowError();
        await SaveEvidence(builtIn.StepEvidence!, jobId, executionId);
        var steps = Substitute.For<StepStorageProxy>();
        var legacy = new JobStepState { Id = new(jobId, JobStepId.New()) };
        steps.GetForJob(jobId).Returns(Task.FromResult(fail_capture
            ? (Catch<IImmutableList<JobStepState>>)new InvalidOperationException()
            : Catch.Success<IImmutableList<JobStepState>>([legacy])));
        if (unstamped)
        {
            steps.RemoveUnstampedForJob(jobId, Arg.Any<IReadOnlyCollection<JobStepId>>()).Returns(Task.FromResult<Catch>(new InvalidOperationException()));
        }
        else
        {
            steps.RemoveAllForJob(jobId, executionId).Returns(Task.FromResult<Catch>(new InvalidOperationException()));
        }
        var storage = Substitute.For<IJobsStorage>();
        storage.GetFor(key.Scope, key.Namespace).Returns(builtIn with { JobSteps = steps });

        await new JobGrainStorageProvider(storage).ClearStateAsync("state", grainId, grainState);

        if (fail_capture)
        {
            _ = steps.DidNotReceive().RemoveUnstampedForJob(jobId);
            _ = steps.DidNotReceive().RemoveUnstampedForJob(jobId, Arg.Any<IReadOnlyCollection<JobStepId>>());
        }
        else if (unstamped)
        {
            _ = steps.Received(1).RemoveUnstampedForJob(jobId, Arg.Is<IReadOnlyCollection<JobStepId>>(ids => ids.Single() == legacy.Id.JobStepId));
        }
        _ = steps.Received(1).RemoveAllForJob(jobId, executionId);
        (await builtIn.Jobs.GetJob(jobId)).AsT1.ShouldEqual(JobStorageError.NotFound);
        (await builtIn.StepPlans.GetForJob(jobId, incarnation)).AsT0.ShouldBeEmpty();
        (await builtIn.StepEvidence!.Count(jobId, executionId)).AsT0.ShouldBeEmpty();
    }

    static async Task SaveEvidence(IJobStepEvidenceStorage evidence, JobId jobId, Guid executionId)
    {
        var stepId = JobStepId.New();
        (await evidence.RecordPlan(jobId, executionId, [(stepId, JobStepStage.First)])).RethrowError();
        (await evidence.RecordSuccess(jobId, executionId, stepId)).RethrowError();
    }

    static async Task SaveStep(IJobStepStorage steps, JobId jobId, Guid? executionId, JobStepStatus status)
    {
        var stepId = JobStepId.New();
        var step = new JobStepState { Id = new(jobId, stepId), ExecutionStamp = executionId, Status = status };
        (await steps.Save(jobId, stepId, step)).IsSuccess.ShouldBeTrue();
    }
}
