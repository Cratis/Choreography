// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Reactive.Subjects;
using System.Reflection;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OneOf.Types;
using Orleans.TestKit;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager.given;

public class the_manager : Specification
{
    protected TestKitSilo _silo = new();
    protected JobsManager _manager;
    protected JobsManagerKey _managerKey;
    protected IJobsStorage _jobsStorage;
    protected IJobStorage _jobStorage;
    protected IJobWindowStorage _windowStorage;
    protected IJobStepStorage _jobStepStorage;
    protected IJobTypes _jobTypes;
    protected IJobTypeCoverage _jobTypeCoverage;
    protected IOptions<JobsOptions> _options;
    protected CancellationTokenSource _applicationStopping;
    protected Task Rehydration => (Task)typeof(JobsManager).GetField("_rehydration", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_manager)!;
    protected bool _deactivated;

    /// <summary>
    /// Completes when the manager lets go of its activation, so specs can wait on the release itself rather than on the clock.
    /// </summary>
    protected TaskCompletionSource _keepAliveReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected List<JobState> _storedJobs;

    async Task Establish()
    {
        _storedJobs = [];
        _jobsStorage = CreateJobsStorage();
        _jobStorage = Substitute.For<job_storage>();
        _windowStorage = Substitute.For<IJobWindowStorage>();
        _windowStorage.Capabilities.Returns(WindowCapabilities);
        _windowStorage.GetSummaries(Arg.Any<JobQuery>()).Returns(call => ReadSummaries(call.Arg<JobQuery>()));
        _jobStepStorage = Substitute.For<step_storage>();
        _jobStepStorage.GetUnstampedStepIds(Arg.Any<JobId>()).Returns(Task.FromResult(Catch.Success<IReadOnlyCollection<JobStepId>>([])));
        _jobTypes = Substitute.For<IJobTypes>();
        _jobTypeCoverage = Substitute.For<IJobTypeCoverage>();
        _jobTypeCoverage.IsAdvertised(Arg.Any<JobType>()).Returns((bool?)null);
        _jobsStorage.GetFor(Arg.Any<string>(), Arg.Any<string>()).Returns(new JobsStorage(ProvideJobStorage(_jobStorage), _jobStepStorage)
        {
            StepPlans = CreatePlanStore(),
            JobWindow = HasWindowStorage ? _windowStorage : null
        });
        _jobTypes.GetClrTypeFor(Arg.Any<JobType>()).Returns(Result.Failed<Type, IJobTypes.GetClrTypeForError>(IJobTypes.GetClrTypeForError.CouldNotFindType));

        _jobStorage.GetJobs(Arg.Any<JobStatus[]>()).Returns(_ => Task.FromResult(Catch.Success<IImmutableList<JobState>>([.. _storedJobs])));

        // Deliberately unfiltered: the manager must still drop finalized stops itself, whatever the provider returns.
        _jobStorage.GetJobsExcludingFinalizedStops(Arg.Any<JobStatus[]>()).Returns(_ => Task.FromResult(Catch.Success<IImmutableList<JobState>>([.. _storedJobs])));
        _jobStorage.GetJobs(Arg.Any<JobQuery>()).Returns(callInfo =>
        {
            var query = callInfo.Arg<JobQuery>();
            var jobs = _storedJobs.Where(job =>
                (query.Type is null || job.Type == query.Type) &&
                (query.Statuses.Count == 0 || query.Statuses.Contains(job.Status)) &&
                (query.CreatedBefore is null || job.Created < query.CreatedBefore))
                .OrderBy(job => job.Created)
                .ThenBy(job => job.Id)
                .Skip(query.Skip)
                .Take(query.Take)
                .ToImmutableList();
            return Task.FromResult(Catch.Success<IImmutableList<JobState>>(jobs));
        });
        _jobStorage.GetJobSummaries(Arg.Any<JobQuery>()).Returns(call => ReadSummaries(call.Arg<JobQuery>()));
        _jobStorage.GetJob(Arg.Any<JobId>()).Returns(callInfo => Task.FromResult(
            _storedJobs.SingleOrDefault(job => job.Id == callInfo.Arg<JobId>()) ?? Catch.Failed<JobState, Storage.Jobs.JobError>(Storage.Jobs.JobError.NotFound)));
        _jobStorage.Remove(Arg.Any<JobId>()).Returns(Task.FromResult(Catch.Success()));
        _jobStorage.RemoveTerminal(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>()).Returns(Task.FromResult(Catch.Success(false)));
        _jobStorage.RemoveTerminal(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<int>())
            .Returns(Task.FromResult<Catch<bool>>(new NotSupportedException()));

        _jobStepStorage.RemoveAllForJob(Arg.Any<JobId>(), Arg.Any<Guid>()).Returns(Task.FromResult(Catch.Success()));
        _jobStepStorage.RemoveUnstampedForJob(Arg.Any<JobId>(), Arg.Any<IReadOnlyCollection<JobStepId>>()).Returns(Task.FromResult(Catch.Success()));
        _jobStepStorage.GetForJob(Arg.Any<JobId>()).Returns(Task.FromResult(Catch.Success<IImmutableList<JobStepState>>([])));
        _jobStepStorage.GetJobIdsWithSteps().Returns(Task.FromResult(Catch.Success<IReadOnlyCollection<JobId>>([])));

        _options = Substitute.For<IOptions<JobsOptions>>();
        _options.Value.Returns(CreateOptions());
        _applicationStopping = new();
        var applicationLifetime = Substitute.For<IHostApplicationLifetime>();
        applicationLifetime.ApplicationStopping.Returns(_applicationStopping.Token);
        _silo.AddService(applicationLifetime);
        _silo.AddService(_jobsStorage);
        _silo.AddService(CreateLogger());
        _silo.AddService(_jobTypes);
        _silo.AddService(_jobTypeCoverage);
        _silo.AddService(CreateTimeProvider());
        _silo.AddService(_options);
        var loggerFactory = Substitute.For<ILoggerFactory>();
        _silo.AddService(loggerFactory);
        _managerKey = CreateManagerKey();
        _silo.GrainRuntime.Mock
            .Setup(runtime => runtime.DelayDeactivation(It.IsAny<IGrainContext>(), TimeSpan.Zero))
            .Callback(() => _keepAliveReleased.TrySetResult());
        BeforeActivation();
        _manager = await _silo.CreateGrainAsync<JobsManager>(0, _managerKey);
    }

    async Task Destroy()
    {
        if (!_deactivated)
        {
            await _manager.OnDeactivateAsync(new DeactivationReason(DeactivationReasonCode.None, string.Empty), CancellationToken.None);
        }
        _applicationStopping.Dispose();
    }

    Task<Catch<IImmutableList<JobSummary>>> ReadSummaries(JobQuery query)
    {
        var matching = _storedJobs.Where(job => query.Statuses.Contains(job.Status) &&
            (query.CreatedBefore is null || job.Created < query.CreatedBefore));
        if (query.After is { } after)
        {
            matching = matching.Where(job => (job.Created, job.Id.Value).CompareTo((after.Created, after.Id.Value)) > 0);
        }
        if (query.Through is { } through)
        {
            matching = matching.Where(job => (job.Created, job.Id.Value).CompareTo((through.Created, through.Id.Value)) <= 0);
        }
        var ordered = query.NewestFirst
            ? matching.OrderByDescending(job => job.Created).ThenByDescending(job => job.Id)
            : matching.OrderBy(job => job.Created).ThenBy(job => job.Id);
        var summaries = ordered.Take(query.Take).Select(JobSummary.FromState).ToImmutableList();
        return Task.FromResult(Catch.Success<IImmutableList<JobSummary>>(summaries));
    }

    /// <summary>
    /// Lets Castle proxy the default interface methods without a target instance.
    /// </summary>
    public abstract class step_storage : IJobStepStorage
    {
        public abstract Task<Catch> RemoveAllForJob(JobId jobId);
        public abstract Task<Catch> RemoveAllForJob(JobId jobId, Guid executionId);
        public abstract Task<Catch> RemoveUnstampedForJob(JobId jobId);
        public abstract Task<Catch> RemoveUnstampedForJob(JobId jobId, IReadOnlyCollection<JobStepId> stepIds);
        public abstract Task<Catch<IReadOnlyCollection<JobId>>> GetJobIdsWithSteps();
        public abstract Task<Catch<IReadOnlyCollection<JobStepId>>> GetUnstampedStepIds(JobId jobId);
        public abstract Task<Catch> RemoveAllNonFailedForJob(JobId jobId);
        public abstract Task<Catch> Remove(JobId jobId, JobStepId jobStepId);
        public abstract Task<Catch<IImmutableList<JobStepState>>> GetForJob(JobId jobId, params JobStepStatus[] statuses);
        public abstract Task<Catch<int>> CountForJob(JobId jobId, params JobStepStatus[] statuses);
        public abstract Catch<IObservable<IEnumerable<JobStepState>>> ObserveForJob(JobId jobId);
        public abstract Task<Catch<TJobStepState, Storage.Jobs.JobStepError>> Read<TJobStepState>(JobId jobId, JobStepId jobStepId);
        public abstract Task<Catch<None, Storage.Jobs.JobStepError>> Save<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState state);
        public abstract Task<Catch<None, Storage.Jobs.JobStepError>> MoveToFailed<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState jobStepState);
    }

    /// <summary>
    /// Lets Castle proxy the default interface method without a target instance.
    /// </summary>
    public abstract class job_storage : IJobStorage
    {
        public abstract Task<Catch<JobState, Storage.Jobs.JobError>> GetJob(JobId jobId);
        public abstract Task<Catch<IImmutableList<JobState>>> GetJobs(params JobStatus[] statuses);
        public abstract Task<Catch<IImmutableList<JobState>>> GetJobsExcludingFinalizedStops(params JobStatus[] statuses);
        public abstract Task<Catch<IImmutableList<JobState>>> GetJobs(JobQuery query);
        public abstract Task<Catch<IImmutableList<JobSummary>>> GetJobSummaries(JobQuery query);
        public abstract Task<Catch<bool>> TryFailJob(JobId jobId, Guid? expectedExecutionId, JobStatus[] expectedStatuses, int expectedStatusChanges, JobStatusChanged change);
        public abstract Catch<ISubject<IEnumerable<JobState>>> ObserveJobs(params JobStatus[] statuses);
        public abstract Task<Catch> Remove(JobId jobId);
        public abstract Task<Catch<bool>> RemoveTerminal(JobId jobId);
        public abstract Task<Catch<bool>> RemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore);
        public abstract Task<Catch<bool>> RemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore, int expectedStatusChanges);
        public abstract Task<Catch<bool>> TryReopenFailed<TJobState>(JobId jobId, Guid? expectedExecutionId, TJobState reopened);
        public abstract Task<Catch<bool>> TryReopen<TJobState>(JobId jobId, Guid? expectedExecutionId, JobStatus expectedStatus, TJobState reopened);
        public abstract Task<Catch<TJobState, Storage.Jobs.JobError>> Read<TJobState>(JobId jobId);
        public abstract Task<Catch<None, Storage.Jobs.JobError>> Save<TJobState>(JobId jobId, TJobState state);
        public abstract Task<Catch<IImmutableList<TJobState>, Storage.Jobs.JobError>> GetJobs<TJobType, TJobState>(params JobStatus[] statuses);
    }

    protected virtual IJobsStorage CreateJobsStorage() => Substitute.For<IJobsStorage>();

    protected virtual JobsManagerKey CreateManagerKey() => new("event-store", "namespace");

    protected virtual void BeforeActivation()
    {
    }

    protected virtual IJobStorage ProvideJobStorage(IJobStorage storage) => storage;

    protected virtual JobsOptions CreateOptions() => new();

    protected virtual bool HasWindowStorage => false;

    protected virtual JobWindowCapabilities WindowCapabilities =>
        JobWindowCapabilities.OrderedSummaries | JobWindowCapabilities.ConditionalFail | JobWindowCapabilities.FencedRemoval;

    protected virtual TimeProvider CreateTimeProvider() => TimeProvider.System;

    protected virtual IJobStepPlanStorage? CreatePlanStore() => null;

    protected virtual ILogger<JobsManager> CreateLogger() => NullLogger<JobsManager>.Instance;

    protected Task WaitForRehydration() => Rehydration.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System);

    protected Mock<TJob> AddJob<TJob>(JobId id)
        where TJob : class, IJob
    {
        var state = new JobState
        {
            Type = typeof(TJob),
            Id = id,
            Status = JobStatus.Running,
            Created = DateTimeOffset.UtcNow
        };
        _storedJobs.Add(state);
        _jobTypes.GetClrTypeFor(state.Type).Returns(Result.Success<Type, IJobTypes.GetClrTypeForError>(typeof(TJob)));
        return _silo.AddProbe<TJob>(state.Id, keyExtension: new JobKey(_managerKey.Scope, _managerKey.Namespace));
    }
}
