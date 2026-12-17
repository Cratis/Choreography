// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.for_Job.given;
using Cratis.Choreography.Jobs.for_JobStep.given;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using NSubstitute.Extensions;

namespace Cratis.Choreography.Jobs.for_Job.when_completing;

public class with_a_provider_without_stamped_removal : a_job_ready_to_complete
{
    readonly JobStepPlanStorage _plans = new();
    readonly Guid _incarnation = Guid.NewGuid();
    readonly PlannedJobStep _step = new(JobStepId.New(), new JobStepType("step"), new(0), "type", "{}");
    IJobStorage _legacy;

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
        _stateStorage.Configure().WriteStateAsync().Returns(_ => provider.WriteStateAsync("state", grainId, grainState));
        _stateStorage.Configure().ClearStateAsync().Returns(_ => provider.ClearStateAsync("state", grainId, grainState));
    }

    Task Because() => _job.Resume();

    [Fact] async Task should_keep_the_completed_job() => (await _legacy.GetJob(_jobId)).AsT0.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
    [Fact] async Task should_keep_the_referenced_plan() => (await _plans.GetForJob(_jobId, _incarnation)).AsT0.ShouldEqual<PlannedJobStep>([_step]);
    [Fact] void should_not_retry_unsupported_removal() => _silo.TimerRegistry.NumberOfActiveTimers.ShouldEqual(0);
}
