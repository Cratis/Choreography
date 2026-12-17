// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.for_Job.given;
using Cratis.Choreography.Jobs.for_JobStep.given;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using NSubstitute.Extensions;

namespace Cratis.Choreography.Jobs.for_Job.when_completing;

[PerFactSpecificationLifecycle]
public class with_a_provider_without_stamped_removal : a_job_ready_to_complete
{
    readonly JobStepPlanStorage _plans = new();
    readonly Guid _incarnation = Guid.NewGuid();
    readonly PlannedJobStep _step = new(JobStepId.New(), new JobStepType("step"), new(0), "type", "{}");
    IJobStorage _legacy;
    bool _rejectNextTerminalWrite;
    bool _wrapClearError;
    bool _aggregateClearError;

    protected override IJobStepPlanStorage CreatePlanStore() => _plans;

    async Task Establish()
    {
        _job.CurrentState.ExecutionId = Guid.NewGuid();
        _job.CurrentState.StoredStepPlanIncarnation = _incarnation;
        _job.CurrentState.HasStoredStepPlan = true;
        (await _plans.Save(_jobId, _incarnation, [_step])).RethrowError();

        var builtIn = new InMemoryJobsStorage(_jobTypes).GetFor(_jobKey.Scope, _jobKey.Namespace);
        _legacy = new job_storage_without_metadata(builtIn.Jobs);
        var storage = Substitute.For<IJobsStorage>();
        storage.GetFor(_jobKey.Scope, _jobKey.Namespace).Returns(new JobsStorage(_legacy, builtIn.JobSteps) { StepPlans = _plans });
        var provider = new JobGrainStorageProvider(storage);
        var grainId = GrainId.Create(GrainType.Create("job"), GrainIdKeyExtensions.CreateGuidKey(_jobId, _jobKey));
        var grainState = Substitute.For<IGrainState<SomeJobState>>();
        grainState.State.Returns(_ => _stateStorage.State);
        _stateStorage.Configure().WriteStateAsync().Returns(_ =>
        {
            if (_rejectNextTerminalWrite && _job.CurrentState.Status is JobStatus.CompletedSuccessfully)
            {
                _rejectNextTerminalWrite = false;
                return Task.FromException(new InvalidOperationException());
            }
            return provider.WriteStateAsync("state", grainId, grainState);
        });
        _stateStorage.Configure().ClearStateAsync().Returns(async _ =>
        {
            try
            {
                await provider.ClearStateAsync("state", grainId, grainState);
            }
            catch (JobGrainStorageProviderError error) when (_wrapClearError)
            {
                var wrapper = new OrleansException("Storage provider failed to clear state", error);
                throw _aggregateClearError ? new AggregateException(wrapper) : wrapper;
            }
        });
    }

    [Fact]
    public Task should_keep_the_uncleared_job_and_plan_without_a_retry() => KeepTheUnclearedJobAndPlanWithoutARetry(false, false);

    [Fact]
    public Task should_keep_the_uncleared_job_and_plan_without_a_retry_when_orleans_wraps_the_error() => KeepTheUnclearedJobAndPlanWithoutARetry(true, false);

    [Fact]
    public Task should_keep_the_uncleared_job_and_plan_without_a_retry_when_the_wrapped_error_is_aggregated() => KeepTheUnclearedJobAndPlanWithoutARetry(true, true);

    async Task KeepTheUnclearedJobAndPlanWithoutARetry(bool wrap_clear_error, bool aggregate_clear_error)
    {
        _wrapClearError = wrap_clear_error;
        _aggregateClearError = aggregate_clear_error;
        await _job.Resume();

        (await _legacy.GetJob(_jobId)).AsT0.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
        await AssertReferencedPlan();
        _silo.TimerRegistry.NumberOfActiveTimers.ShouldEqual(0);
    }

    [Fact]
    public async Task should_keep_the_referenced_plan_when_a_duplicate_report_saves_the_terminal_state()
    {
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.StartingSteps });
        _job.CurrentState.Progress.SuccessfulSteps = 0;
        _rejectNextTerminalWrite = true;

        (await _job.OnStepSucceeded(_step.Id, JobStepResult.Succeeded())).AsT1.ShouldEqual(JobError.PersistStateError);
        (await _legacy.GetJob(_jobId)).AsT0.Status.ShouldEqual(JobStatus.Running);
        (await _job.OnStepSucceeded(_step.Id, JobStepResult.Succeeded())).IsSuccess.ShouldBeTrue();
        (await _legacy.GetJob(_jobId)).AsT0.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
        await _silo.TimerRegistry.FireAllAsync();

        await AssertReferencedPlan();
    }

    async Task AssertReferencedPlan() => (await _plans.GetForJob(_jobId, _incarnation)).AsT0.ShouldEqual<PlannedJobStep>([_step]);
}
