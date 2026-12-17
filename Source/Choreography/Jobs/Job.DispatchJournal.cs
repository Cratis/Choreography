// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    Guid? _dispatchFenceExecution;
    Task? _dispatchFence;

    bool DispatchIsJournaled => State.UsesStepDispatchJournal && State.ExecutionId is not null;

    void EnrollInDispatchJournal(IReadOnlyCollection<Type> stepTypes)
    {
        var manifest = Storage.StepDispatch is null ? null : ServiceProvider.GetService<IClusterManifestProvider>();
        State.UsesStepDispatchJournal = Storage.StepDispatch is not null && manifest is not null &&
            new ClusterManifestJobStepSuccessEvidenceSupport(manifest, ServiceProvider).GetSupport(
                this.GetGrainId().Type, stepTypes, JobStepDispatchSupportAttribute.PropertyName, JobStepDispatchSupportAttribute.PropertyValue)
            is JobStepSuccessEvidenceSupportState.Supported;
        State.AppliedStepDispatches = [];
    }

    async Task<bool> TryCloseDispatchFence()
    {
        if (!DispatchIsJournaled || Storage.StepDispatch is not { } journal)
        {
            return true;
        }

        // Close the old journal before publishing the replacement. Cleanup may be delayed or fail.
        _dispatchFence = null;
        try
        {
            (await journal.FenceExecution(JobId, State.ExecutionId!.Value)).RethrowError();
            return true;
        }
        catch (Exception exception)
        {
            _logger.FailedWritingState(exception);
            return false;
        }
    }

    async Task OpenDispatchFence(IJobStepDispatchStorage store, Guid execution)
    {
        if (_dispatchFenceExecution != execution)
        {
            _dispatchFenceExecution = execution;
            _dispatchFence = null;
        }

        var opening = _dispatchFence ??= ActivateDispatchExecution(store, execution);
        try
        {
            await opening;
        }
        catch
        {
            if (_dispatchFence == opening)
            {
                _dispatchFence = null;
            }
            throw;
        }
    }

    async Task ActivateDispatchExecution(IJobStepDispatchStorage store, Guid execution)
    {
        var active = await store.SetActiveExecution(JobId, execution);
        active.RethrowError();
        if (!active.AsT0)
        {
            throw new InvalidOperationException("Another execution owns the dispatch journal.");
        }
    }

    async Task<Result<StartJobStepError>> SendDispatch(JobStepId stepId, IJobStep step, GrainId grainId, int? retry)
    {
        if (!DispatchIsJournaled)
        {
            return retry is { } legacyAttempt ? await step.Retry(grainId, legacyAttempt) : await step.Start(grainId);
        }

        var store = Storage.StepDispatch ?? throw new InvalidOperationException("The step dispatch journal is unavailable.");
        var identity = new JobStepDispatchIdentity(State.ExecutionId!.Value, retry ?? 1);
        await OpenDispatchFence(store, identity.Execution);
        if (await HasSettledJournaledDispatch(store, stepId, identity))
        {
            return StartJobStepError.Completed;
        }

        var recorded = await store.RecordDispatch(JobId, identity.Execution, stepId, identity.Attempt, (_jobStepStages.GetValueOrDefault(stepId) ?? JobStepStage.First).Value);
        recorded.RethrowError();
        if (!recorded.AsT0)
        {
            return StartJobStepError.Completed;
        }

        using var carried = identity.Carry();
        var started = retry is { } attempt ? await step.Retry(grainId, attempt) : await step.Start(grainId);
        if (!started.TryGetError(out var error) || error is StartJobStepError.AlreadyStarted)
        {
            (await store.RecordConfirmed(JobId, identity.Execution, stepId, identity.Attempt)).RethrowError();
        }
        return started;
    }

    async Task<bool> HasSettledJournaledDispatch(IJobStepDispatchStorage store, JobStepId stepId, JobStepDispatchIdentity identity)
    {
        if (!_uncertainDispatches.Contains(stepId) && _hasLiveStepTracking)
        {
            return false;
        }
        var existing = await store.ReadStep(JobId, identity.Execution, stepId);
        existing.RethrowError();
        return existing.AsT0 is { Outcome: not null } record && record.Attempt >= identity.Attempt;
    }

    async Task<JobStepDispatchRecord?> ReadNotLaunched(JobStepId stepId)
    {
        if (Storage.StepDispatch is not { } store || State.ExecutionId is not { } execution)
        {
            return null;
        }
        var read = await store.ReadStep(JobId, execution, stepId);
        read.RethrowError();
        if (read.AsT0 is { Outcome: JobStepDispatchOutcome.NotLaunched } record &&
            record.Attempt == _attemptsToRun.GetValueOrDefault(stepId, 1))
        {
            return record;
        }
        return null;
    }

    async Task<Result<JobError>> AcceptJournaledReport(
        JobStepId stepId,
        JobStepDispatchIdentity? identity,
        JobStepDispatchOutcome outcome,
        JobStepResult result)
    {
        var attempt = JobStepAttempt.TakeReported();
        var generation = JobExecutionGeneration.TakeReported();
        if (State.ExecutionId is not { } execution || (identity is { } reported
            ? reported.Execution != execution
            : !IsCurrentLegacyDispatchReport(generation)))
        {
            return Result.Success<JobError>();
        }
        if (Storage.StepDispatch is not { } store)
        {
            return JobError.PersistStateError;
        }

        try
        {
            var dispatch = identity ?? new(execution, attempt);
            var legacy = identity is null ? new LegacyDispatchReport(outcome, result) : (LegacyDispatchReport?)null;
            return await SettleJournaledReport(store, stepId, dispatch, legacy);
        }
        catch (Exception exception)
        {
            _logger.WatchdogFailed(exception);
            return JobError.PersistStateError;
        }
    }

    bool IsCurrentLegacyDispatchReport(long? generation) => DispatchIsJournaled &&
        (generation is not { } reported ||
            (reported > 0 && reported <= ExecutionGeneration() &&
                !State.StatusChanges.Skip((int)reported).Any(change => change.Status is JobStatus.PreparingJob)));

    async Task<Result<JobError>> SettleJournaledReport(
        IJobStepDispatchStorage store,
        JobStepId stepId,
        JobStepDispatchIdentity dispatch,
        LegacyDispatchReport? legacy)
    {
        var record = await ReadMatchingDispatch(store, stepId, dispatch);
        if (record is { Outcome: null } && legacy is { } report)
        {
            record = await SettleLegacyReport(store, dispatch, record, report);
        }
        return record is null ? Result.Success<JobError>() : await ApplyJournaledOutcome(store, dispatch.Execution, record);
    }

    async Task<JobStepDispatchRecord?> ReadMatchingDispatch(IJobStepDispatchStorage store, JobStepId stepId, JobStepDispatchIdentity dispatch)
    {
        var read = await store.ReadStep(JobId, dispatch.Execution, stepId);
        read.RethrowError();
        return read.AsT0 is { } record && record.Attempt == dispatch.Attempt ? record : null;
    }

    async Task<JobStepDispatchRecord?> SettleLegacyReport(
        IJobStepDispatchStorage store,
        JobStepDispatchIdentity dispatch,
        JobStepDispatchRecord record,
        LegacyDispatchReport report)
    {
        // Older silos do not write an outcome. The unique step ID and the reported attempt (1 on
        // releases without retries) must match an existing intent. Only the active fence can settle it.
        var payload = report.Result.SerializeForDispatch(StepPlanSerializerOptions);
        var written = await store.RecordOutcome(JobId, dispatch.Execution, record.StepId, dispatch.Attempt, report.Outcome, payload);
        written.RethrowError();
        return written.AsT0
            ? record with { Outcome = report.Outcome, Result = payload }
            : await ReadMatchingDispatch(store, record.StepId, dispatch);
    }

    async Task RestoreJournaledRetryTracking(Dictionary<JobStepId, IJobStep> tracked)
    {
        if (!State.AppliedStepDispatches.Any(_ => _.RetryAt is not null))
        {
            return;
        }
        var retrySteps = await GetIdAndGrainReferenceJobSteps(JobStepStatus.CompletedWithFailure, JobStepStatus.Failed);
        foreach (var decision in State.AppliedStepDispatches.Where(_ => _.RetryAt is not null))
        {
            if (retrySteps.TryGetValue(decision.StepId, out var step))
            {
                tracked.TryAdd(decision.StepId, step);
            }
        }
    }

    async Task ReconcileDispatchJournal()
    {
        if (Storage.StepDispatch is not { } store || State.ExecutionId is not { } execution)
        {
            return;
        }
        if (State.Status is JobStatus.StartingSteps or JobStatus.Running)
        {
            await OpenDispatchFence(store, execution);
        }

        var read = await store.Read(JobId, execution);
        read.RethrowError();

        // Replay can advance a stage and dispatch another step. Recover every outstanding attempt first.
        foreach (var record in read.AsT0.Where(record => record.Outcome is null))
        {
            TrackOutstandingDispatch(record);
        }
        await RecoverTrackingForFailedAttempts(read.AsT0);
        foreach (var record in read.AsT0.Where(record => record.Outcome is not null))
        {
            if (State.ExecutionId != execution)
            {
                return;
            }
            _ = await ApplyJournaledOutcome(store, execution, record);
        }
    }

    async Task RecoverTrackingForFailedAttempts(IReadOnlyList<JobStepDispatchRecord> records)
    {
        if (State.Status is not (JobStatus.StartingSteps or JobStatus.Running))
        {
            return;
        }
        var missing = records.Where(record => !record.Counted && record.Outcome == JobStepDispatchOutcome.Failed &&
            _jobStepGrains?.ContainsKey(record.StepId) != true).Select(record => record.StepId).ToHashSet();
        if (missing.Count == 0)
        {
            return;
        }

        // The journal, not the step row, established the outcome. Only look up the grain to which a retry can be sent.
        var steps = await GetIdAndGrainReferenceJobSteps(JobStepStatus.CompletedWithFailure, JobStepStatus.Failed);
        _jobStepGrains ??= [];
        foreach (var id in missing)
        {
            if (steps.TryGetValue(id, out var step))
            {
                _jobStepGrains.TryAdd(id, step);
                _started.Add(id);
            }
        }
    }

    void TrackOutstandingDispatch(JobStepDispatchRecord record)
    {
        if (!record.Confirmed && _jobStepGrains?.ContainsKey(record.StepId) == true)
        {
            _uncertainDispatches.Add(record.StepId);
        }
        if (record.Attempt > 1)
        {
            _attemptsToRun[record.StepId] = record.Attempt;
        }
    }

    async Task<Result<JobError>> ApplyJournaledOutcome(
        IJobStepDispatchStorage store, Guid execution, JobStepDispatchRecord record, bool duringDrain = false)
    {
        var (stepId, attempt, _, outcome, payload, counted, stage, _) = record;
        if (outcome is null)
        {
            return JobError.PersistStateError;
        }

        var decision = State.AppliedStepDispatches.FirstOrDefault(_ => _.StepId == stepId && _.Attempt == attempt);

        // Counted may mean the attempt was checkpointed for retry, not that its failure counted toward progress.
        var finalizingRetry = duringDrain && decision?.RetryAt is not null;
        if (counted && !finalizingRetry)
        {
            if (duringDrain && await SaveUnsavedOutcome() is { } unsavedCounted)
            {
                return unsavedCounted;
            }
            RestoreJournaledRetry(decision);
            if (decision?.RetryAt is null && !_pendingRetries.ContainsKey(stepId))
            {
                if (duringDrain)
                {
                    _outcomesCounted.Add(stepId);
                }
                await UnsubscribeJobStep(stepId);
                RemoveTrackedStep(stepId);
                LeaveWindow(stepId);
            }
            _uncertainDispatches.Remove(stepId);
            return Result.Success<JobError>();
        }
        if (decision is null && !duringDrain && !AcceptsStepOutcome(stepId))
        {
            return Result.Success<JobError>();
        }
        if (decision is null && !duringDrain && _accountedByDrain.Contains(stepId))
        {
            return Result.Success<JobError>();
        }
        if (decision is null || finalizingRetry)
        {
            var succeeded = outcome == JobStepDispatchOutcome.Succeeded;
            var result = JobStepResult.RestoreFromDispatch(outcome.Value, payload, StepPlanSerializerOptions);
            var retryAt = !duringDrain && outcome == JobStepDispatchOutcome.Failed && DecidesToRetry(stepId, result, attempt)
                ? DateTimeOffset.UtcNow + GetStepRetryDelay(attempt)
                : (DateTimeOffset?)null;
            decision = new AppliedJobStepDispatch(stepId, attempt, retryAt);
            State.AppliedStepDispatches = [.. State.AppliedStepDispatches.Where(_ => _.StepId != stepId), decision];
            _jobStepStages[stepId] = new(stage);
            _acceptedOutcomes.Add((stepId, attempt));
            if (retryAt is null)
            {
                if (duringDrain)
                {
                    UncountStop(stepId);
                }
                else
                {
                    UncountStopDuringRemoval(stepId);
                }
                OutcomeCounted(stepId);
                _attemptsToRun.Remove(stepId);
                if (succeeded)
                {
                    State.Progress.SuccessfulSteps++;
                }
                else
                {
                    State.Progress.FailedSteps++;
                }
                CountStepOutcomeInStage(stepId, succeeded);

                // The full write includes both the decision and its effects. A partial counter write would
                // leave a crash window in which the outcome could be counted a second time.
                var handled = await PerformStepEventHandling(stepId, result);
                if (!handled.IsSuccess || _stateMayBeUnsaved)
                {
                    return JobError.PersistStateError;
                }
            }
            else if (!(await WriteState()).IsSuccess)
            {
                return JobError.PersistStateError;
            }
        }
        else if (await SaveUnsavedOutcome() is { } unsaved)
        {
            return unsaved;
        }

        if (!counted)
        {
            var checkpoint = await store.RecordCounted(JobId, execution, stepId, attempt);
            if (checkpoint.TryGetException(out var exception))
            {
                _logger.WatchdogFailed(exception);
                return JobError.PersistStateError;
            }
        }
        _uncertainDispatches.Remove(stepId);
        RestoreJournaledRetry(decision);
        if (decision.RetryAt is null)
        {
            State.AppliedStepDispatches = [.. State.AppliedStepDispatches.Where(_ => _ != decision)];
        }
        return Result.Success<JobError>();
    }

    void RestoreJournaledRetry(AppliedJobStepDispatch? decision)
    {
        if (decision is not { RetryAt: { } retryAt } || State.Status is not (JobStatus.StartingSteps or JobStatus.Running) ||
            _jobStepGrains?.ContainsKey(decision.StepId) != true || _attemptsToRun.GetValueOrDefault(decision.StepId) > decision.Attempt)
        {
            return;
        }
        if (_pendingRetries.TryAdd(decision.StepId, (decision.Attempt + 1, retryAt)))
        {
            ArmRetryTimer();
        }
    }

    readonly record struct LegacyDispatchReport(JobStepDispatchOutcome Outcome, JobStepResult Result);
}
