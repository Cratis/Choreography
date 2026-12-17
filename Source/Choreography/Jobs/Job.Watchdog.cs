// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    static readonly TimeSpan _watchdogStartupDelay = TimeSpan.FromSeconds(5);

    IGrainTimer? _watchdogTimer;
    bool _countsFromStorage;

    JobsOptions JobsOptionsOrDefault => ServiceProvider.GetService<IOptions<JobsOptions>>()?.Value ?? new JobsOptions();

    TimeSpan WatchdogInterval => JobsOptionsOrDefault.JobWatchdogInterval;

    /// <summary>
    /// Gets whether the job is interrupted startup that keeps its plan until it reaches Running, so only the resume hook
    /// stands between it and dispatch.
    /// </summary>
    bool IsStartupWhoseResumeHookIsOwed =>
        _resumeHookOwed && !State.DrainPending && HasStepPlan &&
        State.Status is JobStatus.PreparingJob or JobStatus.PreparingSteps or JobStatus.StartingSteps;

    bool WatchdogIsEnabled => WatchdogInterval > TimeSpan.Zero && WatchdogInterval != Timeout.InfiniteTimeSpan;

    bool ShouldWatchRunningJob => State.Status is JobStatus.Running && !State.DrainPending && JobIsPrepared();

    TimeSpan WatchdogStartupDelay => WatchdogInterval > TimeSpan.Zero && WatchdogInterval != Timeout.InfiniteTimeSpan
        ? TimeSpan.FromTicks(Math.Min(WatchdogInterval.Ticks, _watchdogStartupDelay.Ticks))
        : WatchdogInterval;

    /// <summary>
    /// Looks at the steps in storage and finalizes the job when all of them are done, restarts steps whose owner is gone
    /// and keeps the window full.
    /// </summary>
    /// <returns>A task representing the operation.</returns>
    /// <remarks>
    /// The counters the job keeps while steps report to it are a cache. A report that was lost leaves the job running with
    /// every step finished; storage is the record of what happened, so it is what the job is finalized from.
    /// </remarks>
    internal async Task RunWatchdog()
    {
        if (IsStartupWhoseResumeHookIsOwed)
        {
            using var startupScope = _logger.BeginJobScope(JobId, JobKey);
            try
            {
                _ = await HoldDispatchUntilResumeHookSucceeds();
            }
            catch (Exception ex)
            {
                _logger.WatchdogFailed(ex);
            }

            return;
        }

        if (!ShouldWatchRunningJob)
        {
            if (DispatchIsJournaled && State.AppliedStepDispatches.Count != 0)
            {
                // Completion may have been persisted just before a checkpoint write failed.
                try
                {
                    await ReconcileDispatchJournal();
                }
                catch (Exception exception)
                {
                    _logger.WatchdogFailed(exception);
                    return;
                }
            }
            DisposeWatchdog();
            return;
        }

        using var scope = _logger.BeginJobScope(JobId, JobKey);
        try
        {
            if (DispatchIsJournaled)
            {
                await ReconcileDispatchJournal();
                if (!ShouldWatchRunningJob || await HoldDispatchUntilResumeHookSucceeds())
                {
                    return;
                }
                if (State.Progress.IsCompleted && _pendingRetries.Count == 0 && _uncertainDispatches.Count == 0)
                {
                    _ = await HandleCompletionResult(await HandleCompletion());
                    return;
                }
                await RetryStepsWhoseResumeStartThrew();
                await RestartStepsWhoseOwnerIsGone();
                await FillWindow();
                return;
            }

            var counted = await CountStoredStepsByStatus();
            if (!TryGetCounts(counted, out var counts))
            {
                _logger.WatchdogCouldNotCountSteps();
                return;
            }

            await SettleDispatchesFromStorage();
            var notDone = counts.Where(_ => !IsDone(_.Key)).Sum(_ => _.Value);
            if (notDone == 0 && _pendingRetries.Count == 0 && _uncertainDispatches.Count == 0)
            {
                await FinalizeJobWhoseStepsAreAllDone(counts);
                return;
            }

            if (await HoldDispatchUntilResumeHookSucceeds())
            {
                return;
            }

            await RetryStepsWhoseResumeStartThrew();
            await RestartStepsWhoseOwnerIsGone();
            await FillWindow();
        }
        catch (Exception ex)
        {
            _logger.WatchdogFailed(ex);
        }
    }

    /// <summary>
    /// Gets the addresses of the silos that are part of the cluster, or null when that cannot be told.
    /// </summary>
    /// <returns>The silo addresses, formatted as a step records them as the owner of its lease.</returns>
    /// <remarks>
    /// Used to decide whether the owner of an expired step lease is gone. A job that cannot tell answers null, and no
    /// step with a lease is restarted.
    /// </remarks>
    protected virtual async Task<ISet<string>?> GetActiveSilos()
    {
        var hosts = await GrainFactory.GetGrain<IManagementGrain>(0).GetHosts(true);
        return hosts.Keys.Select(_ => _.ToString()).ToHashSet(StringComparer.Ordinal);
    }

    static bool IsDone(JobStepStatus status) =>
        status is JobStepStatus.CompletedSuccessfully or JobStepStatus.CompletedWithFailure or JobStepStatus.Failed or JobStepStatus.Unreachable;

    static bool TryGetCounts(Catch<IReadOnlyDictionary<JobStepStatus, int>> counted, out IReadOnlyDictionary<JobStepStatus, int> counts)
    {
        counts = new Dictionary<JobStepStatus, int>();
        try
        {
            if (counted.TryGetException(out _))
            {
                return false;
            }
            if (!counted.TryGetResult(out var result) || result is null)
            {
                return false;
            }
            counts = result;
            return true;
        }
        catch (InvalidOperationException)
        {
            // A storage that answered nothing at all.
            return false;
        }
    }

    static bool LeaseExpired(JobStepState step, DateTimeOffset now, TimeSpan leaseTimeout)
    {
        // A step written before leases existed has none; it is left alone for one lease period after its last change.
        var lastSign = step.Lease?.LastHeartbeat
            ?? step.StatusChanges.Select(_ => (DateTimeOffset?)_.Occurred).LastOrDefault()
            ?? DateTimeOffset.MinValue;
        return now - lastSign >= leaseTimeout;
    }

    static bool LeaseTimeoutIsEnabled(TimeSpan leaseTimeout) => leaseTimeout > TimeSpan.Zero && leaseTimeout != Timeout.InfiniteTimeSpan;

    static bool LeaseOwnerIsGone(JobStepState step, ISet<string>? activeSilos) =>
        step.Lease is null || activeSilos?.Contains(step.Lease.Owner) == false;

    Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountStoredStepsByStatus()
    {
        var storage = Storage.JobSteps;
        StepStorageDefaultWarning.ExecutionCounts.WarnIfDefault(_logger, storage);
        return storage.CountByStatus(JobId, State.ExecutionId);
    }

    void EnsureWatchdog(TimeSpan dueTime)
    {
        if (_watchdogTimer is not null || !WatchdogIsEnabled)
        {
            return;
        }

        _watchdogTimer = this.RegisterGrainTimer(
            _ => RunWatchdog(),
            new GrainTimerCreationOptions { DueTime = dueTime, Period = WatchdogInterval });
    }

    void DisposeWatchdog()
    {
        _watchdogTimer?.Dispose();
        _watchdogTimer = null;
        _uncertainDispatches.Clear();
        _resumeHookFailures = 0;
        _resumeRetryTicksToSkip = 0;
    }

    /// <summary>
    /// Settles from storage what a lost reply left open: a failed attempt that is durable is accepted as the outcome the
    /// report would have been, and a step whose row is gone stops holding a place in the window.
    /// </summary>
    /// <returns>A task representing the operation.</returns>
    async Task SettleDispatchesFromStorage()
    {
        foreach (var stepId in _uncertainDispatches.ToList())
        {
            if (await ReadStoredStep(stepId) is not { } stored)
            {
                continue;
            }

            var sent = _attemptsToRun.GetValueOrDefault(stepId, 1);
            if (stored.Status is JobStepStatus.CompletedWithFailure &&
                stored.ExecutionStamp == State.ExecutionId &&
                stored.Attempt >= sent &&
                !_acceptedOutcomes.Contains((stepId, stored.Attempt)))
            {
                _logger.AcceptingDurableFailure(stepId, stored.Attempt);
                _uncertainDispatches.Remove(stepId);
                var messages = stored.StatusChanges.LastOrDefault()?.ExceptionMessages?.ToArray() ?? [];
                _ = await AcceptStepFailure(stepId, stored.Attempt, JobStepResult.Failed(messages));
            }
        }

        await ReleasePlacesOfStepsThatAreGone();
    }

    async Task ReleasePlacesOfStepsThatAreGone()
    {
        if (EffectiveMaxActiveSteps is null || _jobStepGrains is null)
        {
            return;
        }

        var window = WindowForCurrentStage();
        if (window.Waiting.Count == 0)
        {
            return;
        }

        foreach (var stepId in window.Active.ToList())
        {
            var read = await TryReadStep(stepId);
            if (read?.TryGetError(out var error) == true && error is Cratis.Choreography.Storage.Jobs.JobStepError.NotFound)
            {
                // A step that succeeded has its row removed. Its report still counts it; the place is free meanwhile.
                _logger.ReleasingSettledWindowPlace(stepId);
                _settledInStorage.Add(stepId);
                _uncertainDispatches.Remove(stepId);
                window.Active.Remove(stepId);
            }
        }
    }

    async Task<Catch<JobStepState, Cratis.Choreography.Storage.Jobs.JobStepError>?> TryReadStep(JobStepId stepId)
    {
        // A step that cannot be read is unknown, and what depends on it waits for the next tick.
        try
        {
            return await Storage.JobSteps.Read<JobStepState>(JobId, stepId);
        }
        catch (Exception ex)
        {
            _logger.WatchdogFailed(ex);
            return null;
        }
    }

    async Task<JobStepState?> ReadStoredStep(JobStepId stepId) =>
        await TryReadStep(stepId) is { } read && read.IsSuccess && read.TryGetResult(out var stored) ? stored : null;

    async Task RetryStepsWhoseResumeStartThrew()
    {
        var tracked = StepsInCurrentStage();
        _uncertainDispatches.RemoveWhere(id => !tracked.ContainsKey(id));
        if (_uncertainDispatches.Count == 0)
        {
            return;
        }

        var retryable = tracked.Where(step => _uncertainDispatches.Contains(step.Key))
            .ToDictionary(step => step.Key, step => step.Value);
        _ = await ResumeCurrentStage(retryable, reportAlreadyRunning: false);
    }

    /// <summary>
    /// Recounts the progress of a running job from the steps in storage when it activates.
    /// </summary>
    /// <returns>A task representing the operation.</returns>
    /// <remarks>
    /// After this, an outcome from a step this activation does not track is one that storage already accounts for,
    /// and is acknowledged without counting it a second time.
    /// </remarks>
    async Task CountStepsFromStorageAfterActivation()
    {
        if (DispatchIsJournaled || State.Status is not JobStatus.Running || IsStaged)
        {
            return;
        }

        try
        {
            if (!TryGetCounts(await CountStoredStepsByStatus(), out var counts))
            {
                return;
            }

            if (!await ReconcileProgressFromCounts(counts))
            {
                return;
            }
            _countsFromStorage = true;
        }
        catch (Exception ex)
        {
            _logger.WatchdogFailed(ex);
        }
    }

    /// <summary>
    /// Recounts the progress from the number of steps per status in storage.
    /// </summary>
    /// <param name="counts">The step counts per status.</param>
    /// <returns>False when the execution carries success evidence and it could not be read, true otherwise.</returns>
    async Task<bool> ReconcileProgressFromCounts(IReadOnlyDictionary<JobStepStatus, int> counts)
    {
        if (UsesSuccessEvidence)
        {
            var evidence = await ReadSuccessEvidence();
            if (evidence is null)
            {
                return false;
            }
            ApplySuccessEvidence(
                evidence,
                counts.Where(_ => _.Key is not JobStepStatus.CompletedSuccessfully).Sum(_ => _.Value),
                counts.GetValueOrDefault(JobStepStatus.Failed) + counts.GetValueOrDefault(JobStepStatus.CompletedWithFailure),
                counts.GetValueOrDefault(JobStepStatus.Unreachable));
            return true;
        }

        // A step that succeeded is normally removed from storage, so what is not in storage and not accounted for as
        // anything else succeeded.
        var failed = counts.GetValueOrDefault(JobStepStatus.Failed) + counts.GetValueOrDefault(JobStepStatus.CompletedWithFailure);
        var unreachable = counts.GetValueOrDefault(JobStepStatus.Unreachable);
        var notSucceeded = counts.Where(_ => _.Key is not JobStepStatus.CompletedSuccessfully).Sum(_ => _.Value);
        State.Progress.FailedSteps = failed;
        State.Progress.UnreachableSteps = unreachable;
        State.Progress.SuccessfulSteps = Math.Max(0, State.Progress.TotalSteps - notSucceeded);
        return true;
    }

    async Task FinalizeJobWhoseStepsAreAllDone(IReadOnlyDictionary<JobStepStatus, int> counts)
    {
        // A silo that was positively found not to write markers can remove a step row without one, so the evidence of an
        // execution that began before it joined can never be complete: the approved mixed-version rule applies. A support
        // that cannot be told keeps deferring.
        _inferSuccessFromAbsence = HasSuccessEvidence && OlderSiloConfirmed();
        try
        {
            await FinalizeJobWhoseStepsAreAllDoneCore(counts);
        }
        finally
        {
            _inferSuccessFromAbsence = false;
        }
    }

    async Task FinalizeJobWhoseStepsAreAllDoneCore(IReadOnlyDictionary<JobStepStatus, int> counts)
    {
        var legacy = !UsesSuccessEvidence;
        if (legacy)
        {
            _logger.FinalizingJobLeftRunningAfterAllStepsCompleted();
            _logger.FinalizingFromAbsenceOfStepRows();
        }

        if (IsStaged)
        {
            if (await ReconcileProgressFromJobSteps() is null)
            {
                return;
            }
        }
        else if (!await ReconcileProgressFromCounts(counts))
        {
            return;
        }

        // Only an execution that recorded its plan fails closed. Without a marker for every planned step the job stays
        // running with its watchdog, so a retry that moved a row during the read cannot finish it early.
        if (!legacy && !State.Progress.IsCompleted)
        {
            _logger.DeferringFinalizationWithoutSuccessEvidence(
                State.PlannedSteps!.Value,
                State.Progress.SuccessfulSteps,
                State.Progress.FailedSteps + State.Progress.UnreachableSteps);
            return;
        }

        if (!legacy)
        {
            _logger.FinalizingJobLeftRunningAfterAllStepsCompleted();
        }

        foreach (var stepId in (_jobStepGrains ?? []).Keys.ToList())
        {
            await UnsubscribeJobStep(stepId);
        }
        ClearTrackedSteps();
        _started.Clear();
        _inFlight.Clear();

        // Completion can still defer after reconciliation. The terminal status change stops the watchdog.
        _ = await HandleCompletionResult(await HandleCompletion());
    }

    bool IsWatchdogRestartCandidate(JobStepState step, DateTimeOffset now, TimeSpan leaseTimeout) =>
        (!IsRunningFromFailedCheckpoint || !OutcomeWasCounted(step.Id.JobStepId)) && LeaseExpired(step, now, leaseTimeout);

    async Task RestartStepsWhoseOwnerIsGone()
    {
        var leaseTimeout = JobsOptionsOrDefault.StepLeaseTimeout;
        if (!LeaseTimeoutIsEnabled(leaseTimeout))
        {
            return;
        }

        var running = await GetStepsOfThisExecution(JobStepStatus.Scheduled, JobStepStatus.Running);
        if (running.TryGetException(out var exception))
        {
            _logger.WatchdogFailed(exception);
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var expired = running.AsT0.Where(step => IsWatchdogRestartCandidate(step, now, leaseTimeout)).ToList();
        if (expired.Count == 0)
        {
            return;
        }

        var activeSilos = expired.Exists(_ => _.Lease is not null) ? await GetActiveSilos() : null;
        var restartable = expired
            .Where(step => LeaseOwnerIsGone(step, activeSilos))
            .ToDictionary(step => step.Id.JobStepId, GetJobStepGrain);
        if (restartable.Count == 0)
        {
            return;
        }

        _logger.RestartingStepsWhoseOwnerIsGone(restartable.Count);
        foreach (var stepId in restartable.Keys)
        {
            _jobStepGrains ??= [];
            _jobStepGrains[stepId] = restartable[stepId];
            _started.Add(stepId);
        }
        _ = await ResumeCurrentStage(restartable, reportAlreadyRunning: false);
    }
}
