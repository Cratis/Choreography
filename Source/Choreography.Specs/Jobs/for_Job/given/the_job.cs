// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Orleans.TestKit;
using Orleans.Utilities;
namespace Cratis.Choreography.Jobs.for_Job.given;

public class the_job : Specification
{
    protected TestKitSilo _silo = new();
    protected SomeJob _job;
    protected JobId _jobId;
    protected JobKey _jobKey;
    protected IJobsStorage _jobsStorage;
    protected IJobStorage _jobStorage;
    protected IJobStepStorage _jobStepStorage;
    protected StepStorageWithCounts _countingStepStorage;
    protected IJobTypes _jobTypes;

    protected List<JobStepState> _storedJobStepStates;

    protected IJobStepPlanStorageSupport? _planStorageSupport;

    protected virtual IJobStepPlanStorage? CreatePlanStore() => null;

    protected virtual IJobStepPlanStorageSupport? CreatePlanStorageSupport() => null;

    protected IJobStepEvidenceStorage? _evidenceStore;
    protected FakeSuccessEvidenceSupport? _evidenceSupport;

    protected virtual IJobStepEvidenceStorage? CreateEvidenceStore() => null;

    protected virtual IJobStepDispatchStorage? CreateDispatchStore() => null;

    /// <summary>
    /// Gets whether every silo of the cluster writes success markers - false stands for a mixed-version cluster mid-upgrade.
    /// </summary>
    protected virtual bool EverySiloWritesSuccessEvidence => true;

    protected virtual JobStepSuccessEvidenceSupportState EvidenceSupport => EverySiloWritesSuccessEvidence ? JobStepSuccessEvidenceSupportState.Supported : JobStepSuccessEvidenceSupportState.Unsupported;

    protected virtual JobsOptions CreateOptions() => new();

    protected virtual IJobStepStorage CreateStepStorage() => _countingStepStorage;

    protected virtual ILogger<Job<SomeRequest, SomeJobState>> JobLogger => NullLogger<Job<SomeRequest, SomeJobState>>.Instance;

    protected int Writes => _silo.StorageStats<SomeJob, SomeJobState>().Writes;

    protected void Admit(params SomeAdmission[] admissions) => _silo.AddService<IEnumerable<IJobAdmission>>(admissions);

    /// <summary>
    /// Makes storage answer the given counts of steps by status.
    /// </summary>
    /// <param name="counts">The counts, as storage has them: a step that succeeded is no longer there.</param>
    protected void CountStepsInStorage(params (JobStepStatus Status, int Count)[] counts) =>
        _countingStepStorage.Counts = counts.ToDictionary(_ => _.Status, _ => _.Count);

    /// <summary>
    /// Makes storage fail counting the steps.
    /// </summary>
    protected void StorageCannotCountSteps() => _countingStepStorage.Counts = null;

    /// <summary>
    /// Makes reading a step answer from the stored steps, as storage does: a step that was removed is not found.
    /// </summary>
    protected void ReadAnswersFromStoredSteps() =>
        _jobStepStorage.Read<JobStepState>(Arg.Any<JobId>(), Arg.Any<JobStepId>()).Returns(call =>
        {
            var id = call.ArgAt<JobStepId>(1);
            var stored = _storedJobStepStates.Find(_ => _.Id.JobStepId == id);
            return Task.FromResult(stored is null
                ? Catch<JobStepState, Storage.Jobs.JobStepError>.Failed(Storage.Jobs.JobStepError.NotFound)
                : Catch<JobStepState, Storage.Jobs.JobStepError>.Success(stored));
        });

    protected int StoredJobStepsWith(JobStepStatus status) => _storedJobStepStates.Count(state => state.Status == status);

    protected Mock<ISomeJobStep> AddJobStep(JobStepId jobStepId, JobStepStage? stage = null)
    {
        var key = new JobStepKey(_jobId, _jobKey.Scope, _jobKey.Namespace);
        _job.StepsToPrepare.Add(new(typeof(ISomeJobStep), jobStepId, key, new SomeRequest(), typeof(object)) { Stage = stage ?? JobStepStage.First });

        var probe = _silo.AddProbe<ISomeJobStep>(jobStepId, keyExtension: key);
        probe.Setup(_ => _.Prepare(It.IsAny<object>(), It.IsAny<JobStepStage>()))
            .Returns((object _, JobStepStage preparedStage) =>
            {
                StoredJobStep(jobStepId).Stage = preparedStage;
                StoredJobStep(jobStepId).IsPrepared = true;
                return Task.FromResult(Result<PrepareJobStepError>.Success());
            });
        probe.Setup(_ => _.ReportStatusChange(It.IsAny<JobStepStatus>()))
            .Returns((JobStepStatus status) =>
            {
                RecordJobStepStatus(jobStepId, status);
                return Task.FromResult(Result<JobStepError>.Success());
            });
        return probe;
    }

    protected JobStepState StoredJobStep(JobStepId jobStepId)
    {
        var state = _storedJobStepStates.Find(_ => _.Id.JobStepId == jobStepId);
        if (state is null)
        {
            state = new JobStepState { Id = new(_jobId, jobStepId), Type = typeof(ISomeJobStep) };
            _storedJobStepStates.Add(state);
        }
        return state;
    }

    protected static JobStepResult Stopped => JobStepResult.Failed(PerformJobStepError.CancelledWithNoResult());

    /// <summary>
    /// Makes a step answer a drain as drained, having persisted the given status as a real step does.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="stepId">The id of the step.</param>
    /// <param name="status">The status the step ends in.</param>
    /// <param name="outcome">The outcome of its run.</param>
    protected void DrainsAs(Mock<ISomeJobStep> step, JobStepId stepId, JobStepStatus status, JobStepResult? outcome) =>
        step.Setup(_ => _.Drain(It.IsAny<long>(), It.IsAny<TimeSpan>())).Returns(() =>
        {
            if (status is JobStepStatus.CompletedSuccessfully)
            {
                _storedJobStepStates.Remove(StoredJobStep(stepId));
            }
            else
            {
                StoredJobStep(stepId).Status = status;
            }
            return Task.FromResult(new JobStepDrainResult(true, status, outcome));
        });

    /// <summary>
    /// Makes a step answer a drain as not drained in time.
    /// </summary>
    /// <param name="step">The step.</param>
    protected static void DoesNotDrain(Mock<ISomeJobStep> step) =>
        step.Setup(_ => _.Drain(It.IsAny<long>(), It.IsAny<TimeSpan>())).ReturnsAsync(new JobStepDrainResult(false, JobStepStatus.Running, null));

    protected void ConfigureSilo()
    {
        _silo.AddService(_jobsStorage);
        _silo.AddService(Serialization.CratisJsonSerializer.CreateSerializerOptions());
        _silo.AddService(_jobTypes);
        _silo.AddService(Options.Create(CreateOptions()));
        if (_planStorageSupport is not null)
        {
            _silo.AddService(_planStorageSupport);
        }
        if (_evidenceStore is not null)
        {
            _evidenceSupport = new FakeSuccessEvidenceSupport(() => EverySiloWritesSuccessEvidence, () => EvidenceSupport);
            _silo.AddService<IJobStepSuccessEvidenceSupport>(_evidenceSupport);
        }
        _silo.AddService(NullLogger<IJob>.Instance);
        _silo.AddService(JobLogger);
        _silo.AddService(NullLogger<ObserverManager<JobStepId, IJobObserver>>.Instance);
        var loggerFactory = Substitute.For<ILoggerFactory>();
        _silo.AddService(loggerFactory);
    }

    void RecordJobStepStatus(JobStepId jobStepId, JobStepStatus status) => StoredJobStep(jobStepId).Status = status;

    async Task Establish()
    {
        _storedJobStepStates = [];
        _jobsStorage = Substitute.For<IJobsStorage>();
        _jobStorage = Substitute.For<for_JobsManager.given.the_manager.job_storage>();
        _jobStepStorage = Substitute.For<IJobStepStorage>();
        _jobStorage.TryReopen(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<JobStatus>(), Arg.Any<SomeJobState>()).Returns(Task.FromResult(Cratis.Monads.Catch.Success(true)));
        _jobTypes = Substitute.For<IJobTypes>();
        _countingStepStorage = new(_jobStepStorage);
        _evidenceStore = CreateEvidenceStore();
        _jobsStorage.GetFor(Arg.Any<string>(), Arg.Any<string>()).Returns(new JobsStorage(_jobStorage, CreateStepStorage()) { StepPlans = CreatePlanStore(), StepEvidence = _evidenceStore, StepDispatch = CreateDispatchStore() });
        _planStorageSupport = CreatePlanStorageSupport();

        // Filtered by status the way the real storage filters, so a step that already completed is not handed back as
        // one still left to run.
        _jobStepStorage.GetForJob(Arg.Any<JobId>(), Arg.Any<JobStepStatus[]>()).Returns(call =>
        {
            var statuses = call.ArgAt<JobStepStatus[]>(1) ?? [];
            var states = statuses.Length == 0 ? _storedJobStepStates : _storedJobStepStates.Where(_ => statuses.Contains(_.Status));
            return Task.FromResult(Catch<IImmutableList<JobStepState>>.Success(states.ToImmutableList()));
        });
        _jobTypes.GetFor(Arg.Any<Type>()).Returns(Result<JobType, IJobTypes.GetForError>.Success(new JobType("SomeJob")));
        ConfigureSilo();
        _jobId = Guid.Parse("fefd1ea0-f739-4d68-8817-6c85f722dec4");
        _jobKey = new("event-store", "namespace");
        _job = await _silo.CreateGrainAsync<SomeJob>(_jobId, _jobKey);
    }
}
