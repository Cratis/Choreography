// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Reactive.Linq;
using System.Runtime.CompilerServices;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OneOf.Types;
using Orleans.Concurrency;
using Orleans.Runtime.Diagnostics;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Represents an implementation of <see cref="IJobsManager"/>.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="JobsManager"/> class.
/// </remarks>
/// <param name="jobsStorage"><see cref="IJobsStorage"/> for resolving underlying storage.</param>
/// <param name="jobTypes"><see cref="IJobTypes"/> that knows about job type associations.</param>
/// <param name="options">Jobs options.</param>
/// <param name="logger">Logger for logging.</param>
[Reentrant]
[GrainType("cratis-orleans-jobs-manager")]
public class JobsManager(
    IJobsStorage jobsStorage,
    IJobTypes jobTypes,
    IOptions<JobsOptions> options,
    ILogger<JobsManager> logger) : Grain, IJobsManager
{
    const int MaxUnresolvableFailurePages = 50;
    const int MaxUnresolvableWarningPages = 4;
    static readonly JobStatus[] _failUnresolvableStatuses = [JobStatus.PreparingJob];
    static readonly JobStatus[] _failUnresolvableRunningStatuses = [JobStatus.Running];
    static readonly JobStatus[] _warnUnresolvableStatuses = [JobStatus.PreparingSteps, JobStatus.Running, JobStatus.StartingSteps];
    static readonly JobStatus[] _interruptedStatuses = [JobStatus.Running, JobStatus.PreparingJob, JobStatus.PreparingSteps, JobStatus.StartingSteps];
    static readonly JobStatus[] _stoppingStatuses = [JobStatus.Stopped, JobStatus.Removing];
    static readonly JobStatus[] _rehydratedStatuses = [.. _interruptedStatuses, .. _stoppingStatuses];
    static readonly JobStatus[] _terminalStatuses = [JobStatus.CompletedSuccessfully, JobStatus.CompletedWithFailures, JobStatus.Failed];

    /// <summary>
    /// Whether a persisted job still needs rehydration. A stop whose stopped hook already ran is settled, and leaving it
    /// alone keeps every historical stopped job out of memory.
    /// </summary>
    static readonly Func<JobState, bool> _needsRehydration = state => !(state.Status is JobStatus.Stopped && state.StopFinalized);

    IJobTypeCoverage? _jobTypeCoverage;
    TimeProvider _timeProvider = TimeProvider.System;

    CancellationTokenSource _rehydrationCancellation = null!;
    IDisposable? _deactivationSubscription;
    bool _deactivationNotificationsUnavailable;
    Task? _rehydrationPreparation;
    Task? _rehydration;
    bool _rehydrationActive;
    bool _rehydrationRequested;
    JobsStorage? _jobsStorageForScope;
    IJobStorage? _jobStorage;
    IJobStepStorage? _jobStepStorage;
    JobsManagerKey _key = JobsManagerKey.NotSet;
    IGrainTimer? _cleanupTimer;
    (DateTimeOffset Created, JobId Id)? _unresolvableRunningCursor;
    bool? _supportsFencedTerminalRemoval;
    bool _warnedAboutUnsupportedWindow;

    /// <inheritdoc/>
    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        this.GetPrimaryKeyLong(out var key);
        _key = key!;
        ServiceProvider.GetService<JobsManagerKeys>()?.Remember(_key);
        _jobTypeCoverage = ServiceProvider.GetService<IJobTypeCoverage>();
        _timeProvider = ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
        var applicationLifetime = ServiceProvider.GetRequiredService<IHostApplicationLifetime>();
        _rehydrationCancellation = CancellationTokenSource.CreateLinkedTokenSource(applicationLifetime.ApplicationStopping);

        _jobsStorageForScope = jobsStorage.GetFor(_key.Scope, _key.Namespace);
        _jobStorage = _jobsStorageForScope.Jobs;
        _jobStepStorage = _jobsStorageForScope.JobSteps;

        var cleanupCadence = options.Value.CleanupCadence;
        _cleanupTimer = this.RegisterGrainTimer(_ => RunScheduledCleanup(), new GrainTimerCreationOptions(cleanupCadence, cleanupCadence));
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task OnDeactivateAsync(DeactivationReason reason, CancellationToken cancellationToken)
    {
        _cleanupTimer?.Dispose();
        try
        {
            await _rehydrationCancellation.CancelAsync();
            if (_rehydration is not null)
            {
                await _rehydration.WaitAsync(cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Orleans bounds teardown; the drain still owns its failures and releases its keep-alive.
        }
        catch (Exception exception)
        {
            logger.UnknownError(exception);
        }
        finally
        {
            _deactivationSubscription?.Dispose();
            _deactivationSubscription = null;
            _rehydrationCancellation.Dispose();
        }
    }

    /// <inheritdoc/>
    public Task<Result<JobId, StartJobError>> Start<TJob, TRequest>(TRequest request)
        where TJob : IJob<TRequest>
        where TRequest : class, IJobRequest
        => Start<TJob, TRequest>(JobId.New(), request);

    /// <inheritdoc/>
    public async Task<Result<JobId, StartJobError>> Start<TJob, TRequest>(JobId jobId, TRequest request)
        where TJob : IJob<TRequest>
        where TRequest : class, IJobRequest
    {
        using var scope = logger.BeginJobsManagerScope(_key);
        logger.StartingJob(jobId);

        return await JobStarter.Start<TJob, TRequest>(GrainFactory, new JobKey(_key.Scope, _key.Namespace), jobId, request);
    }

    /// <inheritdoc/>
    public async Task<bool> Resume(JobId jobId)
    {
        using var scope = logger.BeginJobsManagerScope(_key);

        logger.ResumingJob(jobId);

        return await ResumeJobAndHandleResult(jobId);
    }

    /// <inheritdoc/>
    public async Task<Result<ResumeJobSuccess, ResumeJobError>> ResumeIfRunning(JobId jobId)
    {
        using var scope = logger.BeginJobsManagerScope(_key);

        logger.ResumingJobIfRunning(jobId);

        var outcome = await DoActionOnJobGrain(jobId, async (_, job) =>
        {
            var result = await job.ResumeIfRunning();
            await result.Match(
                success => HandleResumeJobSuccess(jobId, success),
                error => HandleResumeJobError(jobId, error));
            return result;
        });
        return outcome.Match(
            result => result,
            _ => Result.Failed<ResumeJobSuccess, ResumeJobError>(CannotResumeJobError.Unknown));
    }

    /// <inheritdoc/>
    public Task Rehydrate()
    {
        // This grain is reentrant: share both preparation and the background drain, but never make callers
        // wait for a backlog which can take longer than their grain response timeout.
        if (_rehydrationPreparation?.IsCompleted == false)
        {
            return _rehydrationPreparation;
        }
        if (_rehydrationActive)
        {
            _rehydrationRequested = true;
            return Task.CompletedTask;
        }
        return _rehydrationPreparation = PrepareRehydration();
    }

    /// <inheritdoc/>
    public async Task<Cratis.Monads.Result<StopJobError>> Stop(JobId jobId)
    {
        using var scope = logger.BeginJobsManagerScope(_key);

        logger.StoppingJob(jobId);
        var outcome = await DoActionOnJobGrain(jobId, async (_, job) =>
        {
            var stopResult = await job.Stop();
            if (stopResult.TryGetError(out var error))
            {
                await HandleStopJobError(jobId, error);
                return Result.Failed(error);
            }
            return Result.Success<StopJobError>();
        });
        return outcome.Match(result => result, _ => Result.Failed(StopJobError.Unknown));
    }

    /// <inheritdoc/>
    public async Task<Result<int, RetryFailedStepsError>> RetryFailedSteps(JobId jobId)
    {
        using var scope = logger.BeginJobsManagerScope(_key);

        logger.RetryingFailedSteps(jobId);
        var outcome = await DoActionOnJobGrain(jobId, (_, job) => job.RetryFailed());
        return outcome.Match(result => result, _ => Result.Failed<int, RetryFailedStepsError>(RetryFailedStepsError.Unknown));
    }

    /// <inheritdoc/>
    public async Task Delete(JobId jobId)
    {
        using var scope = logger.BeginJobsManagerScope(_key);

        logger.DeletingJob(jobId);
        var deletedJobResult = await DoActionOnJobGrain(jobId, async (jobState, job) =>
        {
            var removeResult = await job.Remove();
            return await removeResult.Match(
                _ => Task.FromResult(true),
                async removeJobError =>
                {
                    await HandleRemoveJobError(jobState.Id, removeJobError);
                    return false;
                });
        });
        if (!deletedJobResult.TryGetResult(out var deletedJob) || !deletedJob)
        {
            logger.FailedToDeleteJob(jobId);
        }
    }

    /// <inheritdoc/>
    public async Task<IImmutableList<JobState>> GetJobsOfType<TJob, TRequest>()
        where TJob : IJob<TRequest>
        where TRequest : class, IJobRequest
    {
        var getJobs = await _jobStorage!.GetJobs<TJob, JobState>();
        return await getJobs.Match(
            Task.FromResult,
            error =>
            {
                logger.UnableToGetJobs(typeof(TJob), error);
                return Task.FromResult<IImmutableList<JobState>>(ImmutableList<JobState>.Empty);
            },
            async error =>
            {
                await HandleUnknownFailure(error);
                return [];
            });
    }

    /// <inheritdoc/>
    public async Task<IImmutableList<JobState>> GetJobs(JobQuery query)
    {
        var getJobs = await _jobStorage!.GetJobs(query);
        return await getJobs.Match(
            Task.FromResult,
            exception =>
            {
                logger.UnableToGetAllJobs(exception);
                return Task.FromResult<IImmutableList<JobState>>(ImmutableList<JobState>.Empty);
            });
    }

    /// <inheritdoc/>
    public async Task<IImmutableList<JobState>> GetAllJobs()
    {
        var getJobs = await _jobStorage!.GetJobs();
        return await getJobs.Match(
            Task.FromResult,
            exception =>
            {
                logger.UnableToGetAllJobs(exception);
                return Task.FromResult<IImmutableList<JobState>>(ImmutableList<JobState>.Empty);
            });
    }

    /// <inheritdoc/>
    public Task CleanupDeadJobs() => CleanupDeadJobs(drainTerminalBacklog: true);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static string UnresolvableJobFailureMessage(JobType type) => $"Job type '{type}' is not registered on any host";

    static bool IsWithinWindowFailureRetention(JobState job, DateTimeOffset cutoff)
    {
        if (job.Status is not JobStatus.Failed || job.StatusChanges.Count < 2)
        {
            return false;
        }
        if (job.StatusChanges[^2].Status is not JobStatus.Running)
        {
            return false;
        }

        var failure = job.StatusChanges[^1];
        return failure.Status is JobStatus.Failed && failure.Occurred >= cutoff &&
            failure.ExceptionMessages.Contains(UnresolvableJobFailureMessage(job.Type), StringComparer.Ordinal);
    }

    static IDisposable ObserveDeactivation(IGrainContext grainContext, CancellationTokenSource cancellation)
    {
        // Orleans 10.3.1: GrainLifecycleEvents is a diagnostic API which may change between minor versions.
        // Keep its type references behind a non-inlined boundary so even JIT/type-loading failures are caught
        // by SubscribeToDeactivation. Observe preparation and the drain, without pinning idle grains.
        // Unlike OnDeactivateAsync, this fires before active requests finish, possibly off-scheduler.
        // Only touch the thread-safe CTS here. Keep-alive prevents idle collection, not initiated deactivation
        // (including migration), so all deactivation reasons must cancel dispatch.
        return GrainLifecycleEvents.AllEvents
            .OfType<GrainLifecycleEvents.Deactivating>()
            .Where(notification => ReferenceEquals(notification.GrainContext, grainContext))
            .Subscribe(_ => cancellation.Cancel());
    }

    /// <summary>
    /// Cleans up dead, stranded and expired jobs.
    /// </summary>
    /// <param name="drainTerminalBacklog">
    /// Whether to keep removing pages of expired terminal jobs while a whole page was removed, rather than one page per run.
    /// Rehydration passes <see langword="false"/>: a backlog must not delay resuming the jobs that are still running.
    /// </param>
    /// <returns>Awaitable task.</returns>
    async Task CleanupDeadJobs(bool drainTerminalBacklog)
    {
        using var scope = logger.BeginJobsManagerScope(_key);

        logger.CleaningUpDeadJobs();

        var now = DateTimeOffset.UtcNow;
        var cleanupOptions = options.Value;
        var deadJobCutoff = now - cleanupOptions.DeadJobThreshold;
        var getPreparingJobs = await _jobStorage!.GetJobs(new JobQuery
        {
            Statuses = [JobStatus.PreparingJob, JobStatus.PreparingSteps],
            CreatedBefore = deadJobCutoff,
            Take = Math.Max(1, cleanupOptions.MaxTerminalJobsPerCleanup)
        });
        await getPreparingJobs.Match(
            CleanupDeadJobsInternal,
            exception =>
            {
                logger.FailedToGetJobsForCleanup(exception);
                return Task.CompletedTask;
            });

        await FinalizeStartingJobsWithAllStepsCompleted(deadJobCutoff);
        await CleanupOrphanedStepPlans();
        await CleanupOrphanedSteps();

        if (cleanupOptions.TerminalJobRetention == Timeout.InfiniteTimeSpan)
        {
            return;
        }

        var terminalJobCutoff = now - cleanupOptions.TerminalJobRetention;
        var pageSize = Math.Max(1, cleanupOptions.MaxTerminalJobsPerCleanup);
        var seen = new HashSet<JobId>();
        var skip = 0;
        do
        {
            var getTerminalJobs = await _jobStorage!.GetJobs(new JobQuery
            {
                Statuses = _terminalStatuses,
                CreatedBefore = terminalJobCutoff,
                Take = pageSize,
                Skip = skip
            });
            if (getTerminalJobs.TryGetException(out var exception))
            {
                logger.FailedToGetJobsForCleanup(exception);
                return;
            }

            var terminalJobs = getTerminalJobs.AsT0;
            var unseen = terminalJobs.Where(job => seen.Add(job.Id)).ToImmutableList();
            var removed = await CleanupTerminalJobs(unseen, terminalJobCutoff);
            if (terminalJobs.Count < pageSize || unseen.Count == 0)
            {
                return;
            }

            // GetJobs supports offsets, not the GetJobSummaries cursor. Only surviving rows still occupy a slot.
            skip += terminalJobs.Count - removed;
        }
        while (drainTerminalBacklog);
    }

    async Task RunScheduledCleanup()
    {
        await CleanupDeadJobs();
        await CleanupUnresolvableJobs(options.Value);
    }

    async Task CleanupUnresolvableJobs(JobsOptions cleanupOptions)
    {
        var timeout = cleanupOptions.UnresolvableJobTimeout;
        var window = cleanupOptions.UnresolvableJobWindow;
        var preparingJobCleanupEnabled = timeout > TimeSpan.Zero;
        if (!preparingJobCleanupEnabled && window <= TimeSpan.Zero)
        {
            return;
        }
        if (_jobTypeCoverage is not { } coverage)
        {
            return;
        }

        using var scope = logger.BeginJobsManagerScope(_key);
        var pageSize = Math.Max(1, cleanupOptions.MaxTerminalJobsPerCleanup);
        if (preparingJobCleanupEnabled)
        {
            var (_, limitReached) = await ScanUnresolvableJobs(
                _failUnresolvableStatuses,
                pageSize,
                MaxUnresolvableFailurePages,
                null,
                summary => InspectUnresolvablePreparingJob(summary, timeout, coverage));
            if (limitReached)
            {
                logger.UnresolvableJobFailureScanLimitReached(MaxUnresolvableFailurePages);
            }
        }

        await ScanUnresolvableResumableJobs(window, preparingJobCleanupEnabled, pageSize, coverage);
    }

    async Task ScanUnresolvableResumableJobs(TimeSpan window, bool warn, int pageSize, IJobTypeCoverage coverage)
    {
        window = await GetSupportedUnresolvableWindow(window);
        var runningCleanupEnabled = window > TimeSpan.Zero;
        if (!warn && !runningCleanupEnabled)
        {
            return;
        }

        HashSet<JobId>? warned = warn ? [] : null;
        var (next, _) = await ScanUnresolvableJobs(
            warn ? _warnUnresolvableStatuses : _failUnresolvableRunningStatuses,
            pageSize,
            MaxUnresolvableWarningPages,
            runningCleanupEnabled ? _unresolvableRunningCursor : null,
            summary => InspectUnresolvableResumableJob(summary, window, coverage, warned));
        _unresolvableRunningCursor = runningCleanupEnabled ? next : null;
    }

    async Task<TimeSpan> GetSupportedUnresolvableWindow(TimeSpan window)
    {
        if (window <= TimeSpan.Zero || await GetFencedTerminalRemovalSupport() is true)
        {
            return window;
        }
        if (_supportsFencedTerminalRemoval is false && !_warnedAboutUnsupportedWindow)
        {
            logger.UnresolvableJobWindowRequiresFencedTerminalRemoval();
            _warnedAboutUnsupportedWindow = true;
        }
        return TimeSpan.Zero;
    }

    async Task<bool?> GetFencedTerminalRemovalSupport()
    {
        if (_supportsFencedTerminalRemoval.HasValue)
        {
            return _supportsFencedTerminalRemoval;
        }

        // A negative history count never matches. This distinguishes a supported conditional miss from the default member.
        var probe = await _jobStorage!.RemoveTerminal(JobId.NotSet, null, null, -1);
        if (probe.TryGetResult(out var removed))
        {
            _supportsFencedTerminalRemoval = !removed;
        }
        else if (probe.TryGetException(out var exception))
        {
            if (exception is NotSupportedException)
            {
                _supportsFencedTerminalRemoval = false;
            }
            else
            {
                logger.FailedToProbeFencedTerminalRemoval(exception);
            }
        }
        return _supportsFencedTerminalRemoval;
    }

    async Task<((DateTimeOffset Created, JobId Id)? Next, bool LimitReached)> ScanUnresolvableJobs(
        JobStatus[] statuses, int pageSize, int pageLimit, (DateTimeOffset Created, JobId Id)? cursor, Func<JobSummary, Task> inspect)
    {
        for (var page = 0; page < pageLimit; page++)
        {
            var result = await _jobStorage!.GetJobSummaries(new JobQuery { Statuses = statuses, After = cursor, Take = pageSize });
            if (!result.TryGetResult(out var summaries))
            {
                if (result.TryGetException(out var exception) && exception is not NotSupportedException)
                {
                    logger.FailedToGetJobsForCleanup(exception);
                }
                return (cursor, false);
            }

            foreach (var summary in summaries)
            {
                await inspect(summary);
            }

            if (summaries.Count < pageSize)
            {
                return (null, false);
            }
            var last = summaries[^1];
            cursor = (last.Created, last.Id);
        }
        return (cursor, true);
    }

    async Task InspectUnresolvablePreparingJob(JobSummary summary, TimeSpan timeout, IJobTypeCoverage coverage)
    {
        if (summary.Status != JobStatus.PreparingJob)
        {
            return;
        }

        var age = GetJobAge(summary);
        if (age >= timeout && !jobTypes.GetClrTypeFor(summary.Type).IsSuccess)
        {
            await TryFailUnresolvableJob(summary, age, coverage, _failUnresolvableStatuses);
        }
    }

    async Task InspectUnresolvableResumableJob(JobSummary summary, TimeSpan window, IJobTypeCoverage coverage, HashSet<JobId>? warned)
    {
        if (warned?.Contains(summary.Id) is true || jobTypes.GetClrTypeFor(summary.Type).IsSuccess)
        {
            return;
        }

        if (await TryFailUnresolvableRunningJob(summary, window, coverage))
        {
            return;
        }

        if (warned is not null && await coverage.IsAdvertised(summary.Type) is not true)
        {
            warned.Add(summary.Id);
            logger.WaitingForHostThatKnowsJobType(summary.Id, summary.Type, summary.Status);
        }
    }

    async Task<bool> TryFailUnresolvableRunningJob(JobSummary summary, TimeSpan window, IJobTypeCoverage coverage)
    {
        if (summary.Status is not JobStatus.Running || window <= TimeSpan.Zero)
        {
            return false;
        }

        // ResumeFailed requires a stamped execution and completed dispatch initialization.
        if (summary.ExecutionId is null || !summary.HasRunningCheckpoint)
        {
            return false;
        }

        var age = GetJobAge(summary);
        return age >= window && await TryFailUnresolvableJob(summary, age, coverage, _failUnresolvableRunningStatuses);
    }

    TimeSpan GetJobAge(JobSummary summary) => _timeProvider.GetUtcNow() - (summary.LastStatusChangeOccurred ?? summary.Created);

    async Task<bool> TryFailUnresolvableJob(JobSummary summary, TimeSpan age, IJobTypeCoverage coverage, JobStatus[] expectedStatuses)
    {
        if (await coverage.IsAdvertised(summary.Type) is not false)
        {
            return false;
        }

        var change = new JobStatusChanged
        {
            Status = JobStatus.Failed,
            Occurred = _timeProvider.GetUtcNow(),
            ExceptionMessages = [UnresolvableJobFailureMessage(summary.Type)]
        };

        // Recheck just before the conditional write. Orleans membership and storage cannot share a transaction.
        if (await coverage.IsAdvertised(summary.Type) is not false)
        {
            return false;
        }

        var failed = await _jobStorage!.TryFailJob(summary.Id, summary.ExecutionId, expectedStatuses, summary.StatusChanges, change);
        if (failed.TryGetException(out var exception))
        {
            logger.UnknownError(exception, summary.Id);
        }
        if (!failed.TryGetResult(out var applied) || !applied)
        {
            return false;
        }

        logger.FailingUnresolvableJob(summary.Id, summary.Type, age);
        return true;
    }

    void SubscribeToDeactivation()
    {
        if (_deactivationNotificationsUnavailable)
        {
            return;
        }
        try
        {
            _deactivationSubscription = ObserveDeactivation(GrainContext, _rehydrationCancellation);
        }
        catch (Exception exception)
        {
            // Log once per activation and retain OnDeactivateAsync/host shutdown cancellation as a fallback.
            _deactivationNotificationsUnavailable = true;
            logger.EarlyDeactivationNotificationsUnavailable(exception);
        }
    }

    async Task PrepareRehydration()
    {
        using var scope = logger.BeginJobsManagerScope(_key);
        var cancellationToken = _rehydrationCancellation.Token;
        cancellationToken.ThrowIfCancellationRequested();

        // Deactivating is emitted only once: subscribe before preparation can yield, not just at dispatch.
        SubscribeToDeactivation();
        var drainStarted = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.Rehydrating();
            await CleanupDeadJobs(drainTerminalBacklog: false).WaitAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var getRunningJobs = await _jobStorage!.GetJobsExcludingFinalizedStops(_rehydratedStatuses).WaitAsync(cancellationToken);
            await getRunningJobs.Match(
                runningJobs =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    DelayDeactivation(Timeout.InfiniteTimeSpan);
                    _rehydration = ResumeJobsInBackground(runningJobs.Where(_needsRehydration), cancellationToken);
                    drainStarted = true;
                    return Task.CompletedTask;
                },
                HandleUnknownFailure);
        }
        finally
        {
            if (!drainStarted)
            {
                _deactivationSubscription?.Dispose();
                _deactivationSubscription = null;
            }
        }
    }

    async Task ResumeJobsInBackground(IEnumerable<JobState> runningJobs, CancellationToken cancellationToken)
    {
        _rehydrationActive = true;

        // Yield onto the grain scheduler, not the thread pool, so even a synchronously completing backlog
        // cannot keep Rehydrate's caller waiting. This work owns its failures and activation lifetime.
        await Task.Yield();
        using var scope = logger.BeginJobsManagerScope(_key);
        try
        {
            await DrainRehydrationPasses(runningJobs, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Undispatched jobs stay in storage for an explicit Rehydrate call or the next host startup.
        }
        catch (Exception exception)
        {
            logger.UnknownError(exception);
        }
        finally
        {
            _deactivationSubscription?.Dispose();
            _deactivationSubscription = null;
            try
            {
                DelayDeactivation(TimeSpan.Zero);
            }
            catch (InvalidOperationException exception)
            {
                // Teardown can invalidate the activation before this continuation runs.
                logger.RehydrationKeepAliveAlreadyReleased(exception);
            }

            // Release everything this pass owns before admitting another one. Task completion happens later.
            _rehydrationActive = false;
        }
    }

    async Task DrainRehydrationPasses(IEnumerable<JobState> runningJobs, CancellationToken cancellationToken)
    {
        while (true)
        {
            await RunBounded(
                runningJobs.OrderBy(state => state.Created).ToList(),
                options.Value.MaxConcurrentRehydration,
                state => ResumeJobAndHandleResult(state, cancellationToken),
                cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!_rehydrationRequested)
            {
                return;
            }

            // Coalesce requests during a drain into a fresh full pass, not another concurrent drain.
            _rehydrationRequested = false;
            await CleanupDeadJobs(drainTerminalBacklog: false).WaitAsync(cancellationToken);
            var discovered = await _jobStorage!.GetJobsExcludingFinalizedStops(_rehydratedStatuses).WaitAsync(cancellationToken);
            discovered.RethrowError();
            runningJobs = discovered.AsT0.Where(_needsRehydration);
        }
    }

    /// <summary>
    /// Finalizes the jobs that were left starting their steps although every step has already finished.
    /// </summary>
    /// <remarks>
    /// The progress for the last step is written before the status that follows from it. A job left in between
    /// is neither dead (it has its steps) nor terminal, so nothing else would ever finish it.
    /// </remarks>
    /// <param name="cutoff">Only jobs created before this are considered.</param>
    /// <returns>Awaitable task.</returns>
    async Task FinalizeStartingJobsWithAllStepsCompleted(DateTimeOffset cutoff)
    {
        var getStartingJobs = await _jobStorage!.GetJobs(new JobQuery
        {
            Statuses = [JobStatus.StartingSteps],
            CreatedBefore = cutoff,
            Take = Math.Max(1, options.Value.MaxTerminalJobsPerCleanup)
        });
        await getStartingJobs.Match(
            async startingJobs =>
            {
                var completed = startingJobs.Where(job => job.Progress is { TotalSteps: > 0, IsCompleted: true }).ToList();
                if (completed.Count > 0)
                {
                    logger.FoundStartingJobsWithAllStepsCompleted(completed.Count);
                    await RunBounded(completed, options.Value.MaxConcurrentCleanup, job => ResumeJobAndHandleResult(job.Id));
                }
            },
            exception =>
            {
                logger.FailedToGetJobsForCleanup(exception);
                return Task.CompletedTask;
            });
    }

    async Task CleanupDeadJobsInternal(IEnumerable<JobState> preparingJobs)
    {
        var deadJobs = new List<JobState>();

        foreach (var job in preparingJobs.Where(job => job.StepPlan is null && !job.HasStoredStepPlan))
        {
            var stepCountResult = await _jobStepStorage!.CountForJob(job.Id);
            var shouldDelete = await stepCountResult.Match(
                count => Task.FromResult(count == 0),
                error =>
                {
                    logger.FailedToGetStepCountForJob(job.Id, error);
                    logger.SkippingJobDueToStepCountError(job.Id);
                    return Task.FromResult(false);
                });

            if (shouldDelete)
            {
                deadJobs.Add(job);
            }
        }

        if (deadJobs.Count > 0)
        {
            logger.FoundDeadJobs(deadJobs.Count);
            await RunBounded(deadJobs, options.Value.MaxConcurrentCleanup, job => Delete(job.Id));
        }
        else
        {
            logger.NoDeadJobsFound();
        }
    }

    /// <summary>
    /// Removes the stored step plans that no job needs any more.
    /// </summary>
    /// <remarks>
    /// A fresh plan incarnation is persisted in non-terminal job state before any plan documents are saved.
    /// Recheck a candidate immediately before deletion, then delete only the incarnation read from those documents.
    /// Reusing a job id cannot publish that incarnation, even between the final read and deletion.
    /// An unreadable or non-terminal job keeps its plans.
    /// </remarks>
    /// <returns>Awaitable task.</returns>
    async Task CleanupOrphanedStepPlans()
    {
        if (_jobsStorageForScope?.StepPlans is not { } stepPlans)
        {
            return;
        }

        try
        {
            var withPlans = await stepPlans.GetJobsWithPlans();
            withPlans.RethrowError();
            foreach (var plan in withPlans.AsT0)
            {
                var jobId = plan.JobId;
                try
                {
                    if (!await IsOrphanedPlan(jobId) || !await IsOrphanedPlan(jobId))
                    {
                        continue;
                    }

                    var removed = await stepPlans.RemoveForJob(jobId, plan.Incarnation);
                    if (removed.TryGetException(out var exception))
                    {
                        logger.FailedToRemoveStoredStepPlan(jobId, exception);
                    }
                }
                catch (Exception exception)
                {
                    logger.FailedToRemoveStoredStepPlan(jobId, exception);
                }
            }
        }
        catch (Exception exception)
        {
            logger.FailedToCleanUpOrphanedStepPlans(exception);
        }
    }

    async Task<bool> IsOrphanedPlan(JobId jobId)
    {
        var job = await _jobStorage!.GetJob(jobId);
        return job.Match(
            state => _terminalStatuses.Contains(state.Status) || (state.Status is JobStatus.Stopped && state.StopFinalized),
            error => error is Storage.Jobs.JobError.NotFound,
            _ => false);
    }

    async Task CleanupOrphanedSteps()
    {
        try
        {
            var owners = await _jobStepStorage!.GetJobIdsWithSteps();
            owners.RethrowError();
            await RunBounded(owners.AsT0, options.Value.MaxConcurrentCleanup, CleanupOrphanedStepsForJob);
        }
        catch (Exception exception)
        {
            logger.FailedToCleanUpOrphanedSteps(exception);
        }
    }

    async Task CleanupOrphanedStepsForJob(JobId jobId)
    {
        var steps = await _jobStepStorage!.GetForJob(jobId);
        steps.RethrowError();
        foreach (var executionId in steps.AsT0.Select(step => step.ExecutionStamp).OfType<Guid>().Distinct())
        {
            // Read after discovering the stamp. If another execution starts after the read, its steps have a new ID.
            var job = await _jobStorage!.GetJob(jobId);

            // A live row without an ID may have been rewritten by an older silo; it cannot prove the stamp is orphaned.
            if (job.Match(state => state.ExecutionId is { } current && current != executionId, error => error is Storage.Jobs.JobError.NotFound, _ => false))
            {
                await RemoveExecutionSteps(jobId, executionId);
            }
        }
    }

    async Task<int> CleanupTerminalJobs(ImmutableList<JobState> terminalJobs, DateTimeOffset cutoff)
    {
        if (terminalJobs.Count == 0)
        {
            return 0;
        }

        logger.FoundTerminalJobs(terminalJobs.Count);
        var removed = 0;
        await RunBounded(terminalJobs, options.Value.MaxConcurrentCleanup, async job =>
        {
            if (await RemoveTerminalJob(job, cutoff))
            {
                removed++;
            }
        });
        return removed;
    }

    async Task<bool> RemoveTerminalJob(JobState job, DateTimeOffset cutoff)
    {
        if (IsWithinWindowFailureRetention(job, cutoff) && await GetFencedTerminalRemovalSupport() is not false)
        {
            return false;
        }

        // A job can resume and fail again without changing its execution ID. Fence the delete by the observed history as well.
        var removeJob = await _jobStorage!.RemoveTerminal(job.Id, job.ExecutionId, cutoff, job.StatusChanges.Count);
        if (removeJob.TryGetException(out var unsupported) && unsupported is NotSupportedException)
        {
            removeJob = await _jobStorage!.RemoveTerminal(job.Id, job.ExecutionId, cutoff);
        }
        var removed = await removeJob.Match(
            removed =>
            {
                if (!removed)
                {
                    logger.SkippedTerminalJobRemoval(job.Id);
                }
                return Task.FromResult(removed);
            },
            exception =>
            {
                logger.FailedToRemoveTerminalJob(job.Id, exception);
                return Task.FromResult(false);
            });

        if (!removed)
        {
            return false;
        }

        // Clear legacy leftovers only after winning the row delete. New executions stamp their steps.
        await RemoveExecutionSteps(job.Id, null);
        if (job.ExecutionId is { } executionId)
        {
            await RemoveExecutionSteps(job.Id, executionId);
        }
        return true;
    }

    async Task RemoveExecutionSteps(JobId jobId, Guid? executionId)
    {
        var removed = executionId is { } stamp
            ? await _jobStepStorage!.RemoveAllForJob(jobId, stamp)
            : await _jobStepStorage!.RemoveUnstampedForJob(jobId);
        if (removed.TryGetException(out var exception))
        {
            logger.FailedToRemoveTerminalJobSteps(jobId, exception);
        }

        if (executionId is { } evidenceExecution && _jobsStorageForScope?.StepEvidence is { } evidence)
        {
            var evidenceRemoved = await evidence.RemoveForExecution(jobId, evidenceExecution);
            if (evidenceRemoved.TryGetException(out var evidenceException))
            {
                logger.FailedToRemoveTerminalJobStepEvidence(jobId, evidenceException);
            }
        }
    }

    async Task RunBounded<T>(IReadOnlyCollection<T> jobs, int maxConcurrency, Func<T, Task> action, CancellationToken cancellationToken = default)
    {
        // Run on the grain's own scheduler (not the thread pool) so grain calls keep their context. One failing
        // job must never stop the others, so every action is isolated.
        using var gate = new SemaphoreSlim(Math.Max(1, maxConcurrency));
        var tasks = jobs.Select(async state =>
        {
            try
            {
                await gate.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await action(state).WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Stop dispatch without waiting for an already in-flight grain call or storage read.
            }
            catch (Exception ex)
            {
                logger.UnknownError(ex);
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks);
    }

    Result<IJob, IJobTypes.GetClrTypeForError> GetJobGrain(JobState jobState) => jobTypes.GetClrTypeFor(jobState.Type)
        .Match(
            jobType => Result<IJob, IJobTypes.GetClrTypeForError>.Success((IJob)GrainFactory.GetGrain(jobType, jobState.Id, new JobKey(_key.Scope, _key.Namespace))),
            error => error);

    async Task<Result<TResult, None>> DoActionOnJobGrain<TResult>(JobId jobId, Func<JobState, IJob, Task<TResult>> doAction)
    {
        try
        {
            var jobStateResult = await _jobStorage!.GetJob(jobId);
            var getJobState = await jobStateResult.Match(
                state => Task.FromResult(Result.Success<JobState, None>(state)),
                async jobError =>
                {
                    await HandleJobStorageError(jobId, jobError);
                    return Result<JobState, None>.Failed(default);
                },
                async exception =>
                {
                    await HandleUnknownFailure(jobId, exception);
                    return Result<JobState, None>.Failed(default);
                });
            if (!getJobState.TryGetResult(out var jobState))
            {
                return Result<TResult, None>.Failed(default);
            }
            return await DoActionOnJobGrain(jobState, doAction);
        }
        catch (Exception ex)
        {
            logger.UnknownError(ex);
            return Result<TResult, None>.Failed(default);
        }
    }

    async Task<Result<TResult, None>> DoActionOnJobGrain<TResult>(JobState jobState, Func<JobState, IJob, Task<TResult>> doAction)
    {
        try
        {
            var getJobGrain = GetJobGrain(jobState);
            if (getJobGrain.TryPickT1(out var getJobGrainError, out var job))
            {
                await HandleGetJobGrainError(jobState.Id, jobState.Type, getJobGrainError);
                return Result<TResult, None>.Failed(default);
            }
            return await doAction(jobState, job);
        }
        catch (Exception ex)
        {
            logger.UnknownError(ex);
            return Result<TResult, None>.Failed(default);
        }
    }

    async Task<bool> ResumeJobAndHandleResult(JobId jobId)
    {
        var outcome = await DoActionOnJobGrain(jobId, ResumeAction(jobId));
        return outcome.Match(taken => taken, _ => false);
    }

    async Task<bool> ResumeJobAndHandleResult(JobState state, CancellationToken cancellationToken)
    {
        // Discovery is a snapshot. Storage has no status-only read, so reload once at dispatch to preserve
        // a Stop issued while this job was queued. Reuse that fresh state for grain resolution, without a
        // second read. Explicit Resume remains unrestricted.
        var outcome = await DoActionOnJobGrain(state.Id, async (currentState, job) =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            // A stop or removal whose silo went away before its steps reported is finished, never resumed: the stop stands.
            if (!_needsRehydration(currentState))
            {
                return false;
            }
            if (_stoppingStatuses.Contains(currentState.Status))
            {
                await (job as IJobStopFinalization ?? job.AsReference<IJobStopFinalization>()).FinalizeStop();
                return true;
            }
            return _interruptedStatuses.Contains(currentState.Status) && await ResumeAction(state.Id)(currentState, job);
        });
        return outcome.Match(taken => taken, _ => false);
    }

    Func<JobState, IJob, Task<bool>> ResumeAction(JobId jobId) => async (_, job) =>
    {
        var resumeResult = await job.Resume();
        await resumeResult.Match(
            success => HandleResumeJobSuccess(jobId, success),
            error => HandleResumeJobError(jobId, error));
        return resumeResult.IsSuccess;
    };

    Task HandleRemoveJobError(JobId jobId, RemoveJobError jobError)
    {
        switch (jobError)
        {
            case RemoveJobError.JobIsCompleted:
                logger.JobIsCompletedAndCannotBeRemovedOrStopped(jobId);
                break;
            case RemoveJobError.JobIsAlreadyBeingRemoved:
                logger.JobIsAlreadyBeingRemoved(jobId);
                break;
            case RemoveJobError.CouldNotPersistRemoval:
                logger.FailedToDeleteJob(jobId);
                break;
            default:
                logger.FailedToRemoveJob(jobId);
                break;
        }
        return Task.CompletedTask;
    }
    Task HandleStopJobError(JobId jobId, StopJobError jobError)
    {
        switch (jobError)
        {
            case StopJobError.JobIsCompleted:
                logger.JobIsCompletedAndCannotBeRemovedOrStopped(jobId);
                break;
            case StopJobError.JobIsNotRunning:
                logger.JobCannotBeStoppedIsNotRunning(jobId);
                break;
            default:
                logger.FailedToStopJob(jobId);
                break;
        }
        return Task.CompletedTask;
    }

    Task HandleGetJobGrainError(JobId jobId, JobType jobType, IJobTypes.GetClrTypeForError error)
    {
        logger.UnableToGetJob(jobId, jobType, error);
        return Task.CompletedTask;
    }

    Task HandleJobStorageError(JobId jobId, Storage.Jobs.JobError jobError)
    {
        switch (jobError)
        {
            case Storage.Jobs.JobError.NotFound:
                logger.JobCouldNotBeFound(jobId);
                break;
            default:
                logger.JobErrorOccurred(jobId, jobError);
                break;
        }
        return Task.CompletedTask;
    }

    Task HandleResumeJobSuccess(JobId jobId, ResumeJobSuccess success)
    {
        switch (success)
        {
            case ResumeJobSuccess.JobAlreadyRunning:
                logger.CannotResumeJobBecauseAlreadyRunning(jobId);
                break;
            case ResumeJobSuccess.JobIsCompleted:
                logger.CannotResumeJobBecauseCompleted(jobId);
                break;
            case ResumeJobSuccess.JobIsNotRunning:
                logger.NotResumingJobBecauseItIsNotRunning(jobId);
                break;
            default:
                return Task.CompletedTask;
        }
        return Task.CompletedTask;
    }

    Task HandleResumeJobError(JobId jobId, ResumeJobError error) => error.Match(
        cannotResumeError => HandleCannotResumeError(jobId, cannotResumeError),
        failedResumingSteps =>
        {
            logger.FailedToResumeJobSteps(jobId, failedResumingSteps.FailedJobSteps);
            return Task.CompletedTask;
        });

    Task HandleCannotResumeError(JobId jobId, CannotResumeJobError jobError)
    {
        switch (jobError)
        {
            case CannotResumeJobError.JobIsNotPrepared:
                logger.CannotResumeUnpreparedJob(jobId);
                break;
            case CannotResumeJobError.JobCannotBeResumed:
                logger.JobCannotBeResumed(jobId);
                break;
            case CannotResumeJobError.NotAdmitted:
                logger.JobNotAdmitted(jobId);
                break;
            case CannotResumeJobError.MissingStepPlan:
                logger.CannotResumeJobWithoutStepPlan(jobId);
                break;
            default:
                logger.FailedResumingJob(jobId);
                break;
        }
        return Task.CompletedTask;
    }

    Task HandleUnknownFailure(JobId jobId, Exception ex)
    {
        logger.UnknownError(ex, jobId);
        return Task.FromException(ex);
    }

    Task HandleUnknownFailure(Exception ex)
    {
        logger.UnknownError(ex);
        return Task.FromException(ex);
    }
}
