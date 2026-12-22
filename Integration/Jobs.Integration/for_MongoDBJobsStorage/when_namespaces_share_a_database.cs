// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.MongoDB;
using Cratis.Choreography.Storage.MongoDB.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using JobStepStorageError = Cratis.Choreography.Storage.Jobs.JobStepError;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBJobsStorage;

[Collection(JobsClusterCollection.Name)]
public class when_namespaces_share_a_database : Specification
{
    readonly string _database = $"shared-jobs-{Guid.NewGuid():N}";
    readonly IMongoClient _client = new MongoClient(JobsClusterFixture.ConnectionString);
    readonly JobId _jobId = JobId.New();
    readonly JobStepId _stepId = JobStepId.New();
    readonly JobStepId _failedStepId = JobStepId.New();
    readonly Guid _execution = Guid.NewGuid();
    readonly JobId _secondOrphan = JobId.New();
    readonly JobId _otherScopeOrphan = JobId.New();
    JobsStorage _first;
    JobsStorage _second;
    JobsStorage _otherScope;
    JobStatus _firstStatus;
    Catch<JobState, JobStorageError> _firstJob;
    PartitionContents _secondContents;
    PartitionContents _otherScopeContents;

    async Task Establish()
    {
        var services = JobsClusterFixture.Shared.Services;
        var options = new MongoDBJobsStorageOptions
        {
            DatabaseNameResolver = (_, _) => _database,
            SeparateNamespacesInSharedDatabases = true
        };
        options.SharedDatabases.Add(_database);
        var storage = new MongoDBJobsStorage(
            _client,
            services.GetRequiredService<IJobTypes>(),
            services.GetRequiredService<ICustomSerializers>(),
            Options.Create(options),
            NullLoggerFactory.Instance,
            services);
        _first = await storage.GetForAsync("scope-1", "first");
        _second = await storage.GetForAsync("scope-1", "second");
        _otherScope = await storage.GetForAsync("scope-2", "first");
        await Seed(_first, "first", 1, JobId.New());
        await Seed(_second, "second", 2, _secondOrphan);
        await Seed(_otherScope, "other scope", 3, _otherScopeOrphan);
    }

    async Task Because()
    {
        (await _first.JobWindow!.TryFail(_jobId, _execution, [JobStatus.Running], 0, new() { Status = JobStatus.Failed })).RethrowError();
        _firstStatus = (await _first.Jobs.GetJob(_jobId)).GetResult().Status;
        (await _first.Jobs.Remove(_jobId)).RethrowError();
        (await _first.JobSteps.RemoveAllForJob(_jobId)).RethrowError();
        (await _first.StepPlans!.RemoveForJob(_jobId, _execution)).RethrowError();
        (await _first.StepDispatch!.RemoveForJob(_jobId)).RethrowError();
        (await _first.StepEvidence!.RemoveForJob(_jobId)).RethrowError();
        _firstJob = await _first.Jobs.GetJob(_jobId);
        _secondContents = await Read(_second);
        _otherScopeContents = await Read(_otherScope);
    }

    [Fact] void should_change_the_first_job_status() => _firstStatus.ShouldEqual(JobStatus.Failed);

    [Fact] void should_remove_the_first_job() => _firstJob.AsT1.ShouldEqual(JobStorageError.NotFound);

    [Theory]
    [InlineData(false, "second")]
    [InlineData(true, "other scope")]
    void should_keep_the_other_job_running(bool otherScope, string name)
    {
        var job = Contents(otherScope).Job.GetResult();
        (job.Details.Value, job.Status).ShouldEqual((name, JobStatus.Running));
    }

    [Theory]
    [InlineData(false, "second")]
    [InlineData(true, "other scope")]
    void should_list_only_its_job(bool otherScope, string name) => Contents(otherScope).Jobs.Single().Details.Value.ShouldEqual(name);

    [Theory]
    [InlineData(false, "second")]
    [InlineData(true, "other scope")]
    void should_keep_its_own_active_and_failed_steps(bool otherScope, string name) =>
        (Contents(otherScope).Step.GetResult().Item, Contents(otherScope).FailedStep.GetResult().Item).ShouldEqual((name, name));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_discover_only_its_job_ids_with_steps(bool otherScope) =>
        Contents(otherScope).JobsWithSteps.ToHashSet().SetEquals([_jobId, Orphan(otherScope)]).ShouldBeTrue();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    void should_discover_only_its_job_ids_with_plans(bool otherScope) =>
        Contents(otherScope).JobsWithPlans.Select(key => key.JobId).ToHashSet().SetEquals([_jobId, Orphan(otherScope)]).ShouldBeTrue();

    [Theory]
    [InlineData(false, "second")]
    [InlineData(true, "other scope")]
    void should_keep_its_own_plan(bool otherScope, string name) => Contents(otherScope).Plan.Single().RequestJson.ShouldEqual(name);

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    void should_keep_its_own_dispatch(bool otherScope, int attempt) => Contents(otherScope).Dispatch!.Attempt.ShouldEqual(attempt);

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 3)]
    void should_keep_its_own_evidence(bool otherScope, int stage) => Contents(otherScope).Evidence.Single().ShouldEqual(new JobStepEvidenceCount(new(stage), 1, 1));

    Task Destroy() => _client.DropDatabaseAsync(_database, CancellationToken.None);

    PartitionContents Contents(bool otherScope) => otherScope ? _otherScopeContents : _secondContents;

    JobId Orphan(bool otherScope) => otherScope ? _otherScopeOrphan : _secondOrphan;

    async Task Seed(JobsStorage storage, string name, int stage, JobId orphan)
    {
        (await storage.Jobs.Save(_jobId, new JobState
        {
            Id = _jobId,
            Type = typeof(IntegrationJob),
            Details = name,
            Status = JobStatus.Running,
            ExecutionId = _execution
        })).RethrowError();
        await SeedStepsAndPlan(storage, _jobId, name);
        await SeedStepsAndPlan(storage, orphan, name);
        (await storage.StepDispatch!.SetActiveExecution(_jobId, _execution)).RethrowError();
        (await storage.StepDispatch.RecordDispatch(_jobId, _execution, _stepId, stage)).RethrowError();
        (await storage.StepEvidence!.RecordPlan(_jobId, _execution, [(_stepId, new(stage))])).RethrowError();
        (await storage.StepEvidence.RecordSuccess(_jobId, _execution, _stepId)).RethrowError();
    }

    async Task SeedStepsAndPlan(JobsStorage storage, JobId jobId, string name)
    {
        (await storage.JobSteps.Save(jobId, _stepId, new IntegrationJobStepState
        {
            Id = new(jobId, _stepId),
            Type = typeof(IIntegrationJobStep),
            Status = JobStepStatus.Running,
            Item = name
        })).RethrowError();
        (await storage.JobSteps.Save(jobId, _failedStepId, new IntegrationJobStepState
        {
            Id = new(jobId, _failedStepId),
            Type = typeof(IIntegrationJobStep),
            Status = JobStepStatus.Failed,
            Item = name
        })).RethrowError();
        (await storage.StepPlans!.Save(jobId, _execution, [new(_stepId, typeof(IIntegrationJobStep), new(0), "request", name)])).RethrowError();
    }

    async Task<PartitionContents> Read(JobsStorage storage) => new(
        await storage.Jobs.GetJob(_jobId),
        (await storage.Jobs.GetJobs()).GetResult(),
        await storage.JobSteps.Read<IntegrationJobStepState>(_jobId, _stepId),
        await storage.JobSteps.Read<IntegrationJobStepState>(_jobId, _failedStepId),
        (await storage.JobSteps.GetJobIdsWithSteps()).GetResult(),
        (await storage.StepPlans!.GetJobsWithPlans()).GetResult(),
        (await storage.StepPlans.GetForJob(_jobId, _execution)).GetResult(),
        (await storage.StepDispatch!.ReadStep(_jobId, _execution, _stepId)).GetResult(),
        (await storage.StepEvidence!.Count(_jobId, _execution)).GetResult());

    sealed record PartitionContents(
        Catch<JobState, JobStorageError> Job,
        IReadOnlyList<JobState> Jobs,
        Catch<IntegrationJobStepState, JobStepStorageError> Step,
        Catch<IntegrationJobStepState, JobStepStorageError> FailedStep,
        IReadOnlyCollection<JobId> JobsWithSteps,
        IReadOnlyList<JobStepPlanKey> JobsWithPlans,
        IReadOnlyList<PlannedJobStep> Plan,
        JobStepDispatchRecord? Dispatch,
        IReadOnlyList<JobStepEvidenceCount> Evidence);
}
