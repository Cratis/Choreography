// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orleans.Configuration;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    readonly HashSet<JobStepId> _accountedByDrain = [];
    Dictionary<JobStepId, IJobStep>? _drainTargets;
    bool _drainReconcilesFromSteps;
    IGrainTimer? _drainTimer;

    bool DrainHasAlreadySettled => State.Status is JobStatus.Stopped && State.Progress.IsStopped && _drainTargets!.Count == 0;

    bool DrainStepsAreAccountedFor => State.Progress.IsStopped || State.Progress.IsCompleted;

    bool DrainNeedsRecount => _drainReconcilesFromSteps || !DrainStepsAreAccountedFor;

    TimeSpan StepStopTimeout =>
        ServiceProvider.GetService<IOptions<JobsOptions>>()?.Value?.StepStopTimeout ?? new JobsOptions().StepStopTimeout;

    /// <inheritdoc/>
    /// <remarks>
    /// A step counts as drained only when it answered the drain itself. A report the step sends meanwhile counts the
    /// step if nothing has yet, but never settles the drain. Implementations of
    /// <see cref="OnStepCompletedOrStopped"/> and <see cref="OnStopped"/> must tolerate running again for the same
    /// step or stop: a drain completed after the job went away runs them for what it finds.
    /// </remarks>
    public async Task<JobDrainStatus> StopAndDrain(TimeSpan timeout)
    {
        using var scope = _logger.BeginJobScope(JobId, JobKey);
        return await Drain(BoundedByResponseTimeout(timeout));
    }

    static bool IsJournaledRunOutcome(JobStepDispatchRecord record) =>
        record.Outcome is JobStepDispatchOutcome.Succeeded or JobStepDispatchOutcome.Failed or JobStepDispatchOutcome.ResultTooLarge;

    /// <summary>
    /// Completes a drain that an earlier activation began and did not settle.
    /// </summary>
    /// <remarks>
    /// A grain timer, so activation does not wait for the steps, and the drain holds a turn of its own.
    /// </remarks>
    void CompleteDrainAfterActivation()
    {
        _drainTimer = this.RegisterGrainTimer(
            async _ =>
            {
                _drainTimer?.Dispose();
                _drainTimer = null;
                if (!State.DrainPending)
                {
                    return;
                }

                using var scope = _logger.BeginJobScope(JobId, JobKey);
                try
                {
                    _logger.CompletedPendingDrainAfterActivation(await Drain(BoundedByResponseTimeout(StepStopTimeout)));
                }
                catch (Exception ex)
                {
                    _logger.FailedCompletingPendingDrain(ex);
                }
            },
            new GrainTimerCreationOptions { DueTime = TimeSpan.Zero, Period = Timeout.InfiniteTimeSpan });
    }

    async Task<JobDrainStatus> Drain(TimeSpan timeout)
    {
        var elapsed = Stopwatch.StartNew();
        if (ExecutionGeneration() == 0)
        {
            return JobDrainStatus.Drained;
        }
        if (State.Status is JobStatus.CompletedSuccessfully or JobStatus.CompletedWithFailures)
        {
            return JobDrainStatus.Completed;
        }
        if (State.Status is JobStatus.Failed)
        {
            return await DrainStepsOfFailedJob(timeout, elapsed);
        }

        if (!State.DrainPending)
        {
            await FindStepsToDrain();

            // Asked again after the drain settled: nothing has changed, so nothing is written or run again.
            if (DrainHasAlreadySettled)
            {
                _drainTargets = null;
                return JobDrainStatus.Drained;
            }
            await BeginDrain();
        }
        else if (_drainTargets is null)
        {
            await FindStepsToDrain();
        }

        // Reports are judged against this activation's tracking only once the drain it builds on is durable.
        _hasLiveStepTracking = true;

        var drained = await DrainEach(_drainTargets!, timeout, elapsed);
        if (!await AccountForDrainedSteps(drained))
        {
            return JobDrainStatus.TimedOut;
        }
        if (_drainTargets!.Count > 0)
        {
            _logger.DrainTimedOut(_drainTargets.Count);
            return await DrainNotSettled();
        }

        return await SettleDrain();
    }

    async Task<JobDrainStatus> DrainNotSettled()
    {
        // An activation that did not see every step's outcome recounts from what the steps persisted. One that tracked
        // its steps keeps its own counts: a failure is reported before the step persists it, so storage can lag them.
        if (_drainReconcilesFromSteps)
        {
            await ReconcileProgressFromJobSteps(countStopped: true);
        }
        _ = await WriteState();
        return JobDrainStatus.TimedOut;
    }

    async Task FindStepsToDrain()
    {
        var targets = new Dictionary<JobStepId, IJobStep>();
        if (!_hasLiveStepTracking)
        {
            // An activation that has not run its steps knows them only from storage, stopped ones included.
            _jobStepGrains = await GetIdAndGrainReferenceForNonCompletedJobSteps();
            _drainReconcilesFromSteps = true;
        }
        else
        {
            // A step whose report this activation accepted may still be persisting its outcome.
            targets = await GetIdAndGrainReferenceJobSteps(JobStepStatus.Scheduled, JobStepStatus.Running, JobStepStatus.Unknown);
        }

        foreach (var (stepId, step) in _jobStepGrains ?? [])
        {
            targets[stepId] = step;
        }

        // Steps in a stage that never started have nothing to drain.
        _drainTargets = targets.Where(_ => IsInStartedStage(_.Key)).ToDictionary(_ => _.Key, _ => _.Value);
    }

    bool IsInStartedStage(JobStepId stepId) =>
        !IsStaged ||
        (_jobStepStages.TryGetValue(stepId, out var stage) && State.Progress.Stages.Any(_ => _.Stage == stage && _.IsStarted));

    async Task BeginDrain()
    {
        // The stop and the pending drain are one write, so a job that goes away from here completes the drain.
        _logger.BeginningDrain();
        var written = await WriteOrUndo(() =>
        {
            if (State.Status is not (JobStatus.Stopped or JobStatus.Removing))
            {
                StatusChanged(JobStatus.Stopped);
            }
            State.DrainPending = true;
        });
        if (written.TryGetException(out var exception))
        {
            // No step is drained under a stop that a restart would not find.
            ExceptionDispatchInfo.Throw(exception);
        }

        _startStepsTimer?.Dispose();
        _startStepsTimer = null;
        DisposeStageAdmissionTimer();
        if (DispatchIsJournaled)
        {
            // The durable decisions, not the retry timer, settle failed attempts during drain.
            _retryTimer?.Dispose();
            _retryTimer = null;
            _pendingRetries.Clear();
        }
    }

    async Task<List<(JobStepId StepId, JobStepDrainResult Result)>> DrainEach(Dictionary<JobStepId, IJobStep> steps, TimeSpan timeout, Stopwatch elapsed)
    {
        var generation = ExecutionGeneration();
        var drained = new List<(JobStepId StepId, JobStepDrainResult Result)>();
        foreach (var chunk in steps.ToList().Chunk(MaxConcurrentJobStepStartups))
        {
            var remaining = timeout > elapsed.Elapsed ? timeout - elapsed.Elapsed : TimeSpan.Zero;
            var results = await Task.WhenAll(chunk.Select(step => TryDrain(step.Key, step.Value, generation, remaining)));
            drained.AddRange(results.Where(_ => _.Result is { Drained: true }).Select(_ => (_.StepId, _.Result!)));
        }
        return drained;
    }

    async Task<(JobStepId StepId, JobStepDrainResult? Result)> TryDrain(JobStepId stepId, IJobStep step, long generation, TimeSpan timeout)
    {
        try
        {
            return (stepId, await (step as IJobStepDrain ?? step.AsReference<IJobStepDrain>()).Drain(generation, timeout));
        }
        catch (Exception ex)
        {
            // A step hosted by a release without drain, or one that cannot be reached, is not drained.
            _logger.FailedDrainingJobStep(ex, stepId);
            return (stepId, null);
        }
    }

    async Task<bool> AccountForDrainedSteps(List<(JobStepId StepId, JobStepDrainResult Result)> drained)
    {
        if (DispatchIsJournaled)
        {
            return await AccountForJournaledDrain(drained);
        }
        foreach (var (stepId, result) in drained)
        {
            await AccountForDrainedStep(stepId, result);
        }
        return true;
    }

    async Task<bool> AccountForJournaledDrain(List<(JobStepId StepId, JobStepDrainResult Result)> drained)
    {
        if (Storage.StepDispatch is not { } store || State.ExecutionId is not { } execution)
        {
            return false;
        }

        try
        {
            var read = await store.Read(JobId, execution);
            read.RethrowError();

            // A successful step may already have removed its row before a cold drain finds its targets.
            // Only the attempt journal proves and checkpoints a terminal outcome, not the drain reply.
            var pendingRetries = State.AppliedStepDispatches.Where(_ => _.RetryAt is not null)
                .Select(_ => _.StepId).ToHashSet();
            var terminal = new HashSet<JobStepId>();
            foreach (var record in read.AsT0.Where(IsJournaledRunOutcome))
            {
                if (!(await ApplyJournaledOutcome(store, execution, record, duringDrain: true)).IsSuccess)
                {
                    return false;
                }
                terminal.Add(record.StepId);
                UncountStop(record.StepId);
            }

            foreach (var (stepId, result) in drained)
            {
                await AccountForJournaledDrainReply(stepId, result, terminal.Contains(stepId), pendingRetries.Contains(stepId));
            }
            return true;
        }
        catch (Exception exception)
        {
            _logger.Failed(exception);
            return false;
        }
    }

    async Task AccountForJournaledDrainReply(JobStepId stepId, JobStepDrainResult result, bool terminal, bool awaitingRetry)
    {
        if (terminal)
        {
            _drainTargets!.Remove(stepId);
        }
        else if (result.Status is not (JobStepStatus.CompletedSuccessfully or JobStepStatus.CompletedWithFailure or JobStepStatus.Failed))
        {
            await AccountForDrainedStep(stepId, result);
        }
        else if (awaitingRetry)
        {
            // There is no newer run to stop yet. The prior attempt's failure already chose a retry.
            await AccountForDrainedStep(stepId, new(true, JobStepStatus.Stopped, null));
        }
    }

    async Task AccountForDrainedStep(JobStepId stepId, JobStepDrainResult result)
    {
        _drainTargets!.Remove(stepId);
        _accountedByDrain.Add(stepId);

        // A step whose report this activation accepted has been counted and is no longer tracked.
        if (_jobStepGrains?.ContainsKey(stepId) != true)
        {
            return;
        }

        switch (result.Status)
        {
            case JobStepStatus.CompletedSuccessfully:
                OutcomeCounted(stepId);
                State.Progress.SuccessfulSteps++;
                CountStepOutcomeInStage(stepId, succeeded: true);
                break;
            case JobStepStatus.CompletedWithFailure or JobStepStatus.Failed:
                OutcomeCounted(stepId);
                State.Progress.FailedSteps++;
                CountStepOutcomeInStage(stepId, succeeded: false);
                break;
            default:
                _ = CountStop(stepId);
                break;
        }

        if (result.Outcome is { } outcome)
        {
            try
            {
                await OnStepCompletedOrStopped(stepId, outcome);
            }
            catch (Exception ex)
            {
                _logger.FailedHandlingDrainedJobStep(ex, stepId);
            }
        }
        await UnsubscribeJobStep(stepId);
        RemoveTrackedStep(stepId);
    }

    async Task<JobDrainStatus> SettleDrain()
    {
        // Counts kept by an activation that did not see every step's outcome are recounted from what the steps persisted.
        if (DrainNeedsRecount && await ReconcileProgressFromJobSteps(countStopped: true) is null)
        {
            return await DrainNotSettled();
        }

        // Drained promises that the stopped hook ran, which it does only for progress with nothing left to run.
        if (!DrainStepsAreAccountedFor)
        {
            _logger.DrainLeftStepsUnaccounted();
            return await DrainNotSettled();
        }

        State.DrainPending = false;
        if ((await HandleCompletionResult(await HandleCompletion())).IsSuccess)
        {
            _drainTargets = null;
            _drainReconcilesFromSteps = false;
            _logger.Drained();
            return JobDrainStatus.Drained;
        }

        // Not durable, so not settled: the next call settles again.
        State.DrainPending = true;
        return JobDrainStatus.TimedOut;
    }

    async Task<JobDrainStatus> DrainStepsOfFailedJob(TimeSpan timeout, Stopwatch elapsed)
    {
        var steps = await GetIdAndGrainReferenceJobSteps(JobStepStatus.Scheduled, JobStepStatus.Running, JobStepStatus.Unknown);

        // A step this activation tracks can still run although its row is gone or lags behind.
        foreach (var (stepId, step) in _jobStepGrains ?? [])
        {
            steps[stepId] = step;
        }
        var drained = await DrainEach(steps, timeout, elapsed);
        _failedJobHasUndrainedSteps = drained.Count != steps.Count;
        return _failedJobHasUndrainedSteps ? JobDrainStatus.TimedOut : JobDrainStatus.Completed;
    }

    TimeSpan BoundedByResponseTimeout(TimeSpan timeout)
    {
        // Reports queued behind the drain's turn must not time out waiting for it, so the turn ends well within
        // the response timeout: half of it, less a margin for the hooks and writes that follow the wait.
        var responseTimeout = ServiceProvider.GetService<IOptions<SiloMessagingOptions>>()?.Value?.ResponseTimeout ?? new SiloMessagingOptions().ResponseTimeout;
        var bound = (responseTimeout / 2) - (responseTimeout / 10);
        if (timeout == Timeout.InfiniteTimeSpan || timeout > bound)
        {
            return bound;
        }
        return timeout < TimeSpan.Zero ? TimeSpan.Zero : timeout;
    }
}
