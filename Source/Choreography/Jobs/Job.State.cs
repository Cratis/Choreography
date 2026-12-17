// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    bool _stateMayBeUnsaved;

    /// <summary>
    /// Gets a value indicating whether a write may remove the plan. Automatic clear waits for the row delete,
    /// including when a duplicate outcome retries the terminal write.
    /// </summary>
    bool CanRemoveStoredStepPlan => !_clearCompletedState && State.StoredStepPlanIncarnation is not null &&
        (State.Status is JobStatus.CompletedSuccessfully or JobStatus.CompletedWithFailures or JobStatus.Failed ||
        (State.Status is JobStatus.Stopped && State.StopFinalized));

    /// <summary>
    /// Writes persisted state.
    /// </summary>
    /// <returns>A task returning <see cref="Catch"/>.</returns>
    protected Task<Catch> WriteState() => WriteState(null);

    async Task<Catch> WriteState(Func<Task>? write)
    {
        _logger.BeginJobScope(JobId, JobKey);
        try
        {
            await (write?.Invoke() ?? WriteStateAsync());
            _stateMayBeUnsaved = false;
            if (CanRemoveStoredStepPlan)
            {
                await RemoveStoredStepPlan();
            }
            OnStateWritten();
            return Catch.Success();
        }
        catch (Exception e)
        {
            _stateMayBeUnsaved = true;
            _logger.FailedWritingState(e);
            return e;
        }
    }

    void OnStateWritten()
    {
        _stateMayBeUnsaved = false;
        if (State.Status is not (JobStatus.Stopped or JobStatus.Removing))
        {
            ClearStepNotificationRetries();
        }
        if (State.Status is JobStatus.Running)
        {
            // Only a durable reopening may cancel recovery of the previous completion.
            ResetCompletionFinalization();
        }
    }

    async Task<Result<JobError>> WriteStatusChanged(JobStatus status, Exception? exception = null)
    {
        _logger.BeginJobScope(JobId, JobKey);
        try
        {
            _logger.ChangingStatus(status);
            StatusChanged(status, exception);
            var writeStateResult = await WriteState();
            return writeStateResult.Match(_ => Result.Success<JobError>(), _ =>
            {
                _logger.FailedWritingStatusChange(status);
                return JobError.PersistStateError;
            });
        }
        catch (Exception e)
        {
            _logger.Failed(e);
            return JobError.UnknownError;
        }
    }

    /// <summary>
    /// Changes the status and writes it, undoing the change in memory when the write fails.
    /// </summary>
    /// <param name="status">The <see cref="JobStatus"/> to change to.</param>
    /// <returns>True if the change is durable, false if it was undone.</returns>
    /// <remarks>
    /// Used where what follows must only happen on a durable change - such as starting steps in an execution whose
    /// beginning a restart would not find.
    /// </remarks>
    async Task<bool> TryWriteStatusChanged(JobStatus status) => await WriteStatusChangedOrUndo(status) is null;

    /// <summary>
    /// Changes the status and writes it, undoing the change in memory when the write fails.
    /// </summary>
    /// <param name="status">The <see cref="JobStatus"/> to change to.</param>
    /// <returns>Null when the change is durable, otherwise the failure of the write, with the change undone.</returns>
    async Task<Exception?> WriteStatusChangedOrUndo(JobStatus status)
    {
        var written = await WriteOrUndo(() =>
        {
            _logger.ChangingStatus(status);
            StatusChanged(status);
        });
        return written.TryGetException(out var exception) ? exception : null;
    }

    /// <summary>
    /// Applies a change to the status or the pending drain and writes the state, undoing the change in memory when the
    /// write fails.
    /// </summary>
    /// <param name="change">The change to apply.</param>
    /// <param name="reopensTerminal">The terminal status the write reopens, when it is a conditional reopen of that status.</param>
    /// <returns>The outcome of the write.</returns>
    async Task<Catch> WriteOrUndo(Action change, JobStatus? reopensTerminal = null)
    {
        var status = State.Status;
        var statusChanges = State.StatusChanges.Count;
        var drainPending = State.DrainPending;
        var stopFinalized = State.StopFinalized;
        var executionId = State.ExecutionId;
        change();
        var written = reopensTerminal is { } terminal ? await ReopenTerminal(executionId, terminal) : await WriteState();
        if (written.TryGetException(out _))
        {
            while (State.StatusChanges.Count > statusChanges)
            {
                State.StatusChanges.RemoveAt(State.StatusChanges.Count - 1);
            }
            State.Status = status;
            State.DrainPending = drainPending;
            State.StopFinalized = stopFinalized;
        }
        return written;
    }

    /// <summary>
    /// Reopens a terminal job with one conditional write when the store supports it.
    /// </summary>
    /// <param name="executionId">The execution the terminal job has to be of.</param>
    /// <param name="terminal">The terminal status the job has to be in.</param>
    /// <returns>The outcome of the write.</returns>
    /// <remarks>
    /// Retention removes a terminal job conditionally, so it and this reopening cannot both win: a reopening that loses
    /// writes nothing, and a removal that loses keeps the job. Retrying failed steps still supports legacy stores, but
    /// continuing a failed job requires a conditional write.
    /// </remarks>
    async Task<Catch> ReopenTerminal(Guid? executionId, JobStatus terminal)
    {
        try
        {
            var reopened = await Storage.Jobs.TryReopen(JobId, executionId, terminal, State);
            if (reopened.TryGetResult(out var updated))
            {
                if (!updated)
                {
                    return new InvalidOperationException("The terminal job was removed or replaced before it could be reopened");
                }

                OnStateWritten();
                return Catch.Success();
            }
            if (reopened.TryGetException(out var failure) && (terminal is JobStatus.Failed || failure is not NotSupportedException))
            {
                return failure;
            }
        }
        catch (Exception exception)
        {
            return exception;
        }

        return terminal is JobStatus.Failed
            ? new NotSupportedException("Continuing a failed job requires conditional reopen support.")
            : await WriteState();
    }

    bool JobIsRunning() => State.Status is JobStatus.Running or JobStatus.PreparingJob or JobStatus.PreparingSteps or JobStatus.StartingSteps;

    bool JobIsPrepared() => State.StatusChanges.Any(change => change.Status is JobStatus.StartingSteps);

    /// <summary>
    /// Gets the generation of the job's current execution.
    /// </summary>
    /// <returns>The 1-based position in the status history of the change that began the current execution, or 0 when the job never started.</returns>
    /// <remarks>
    /// An execution begins when the job starts preparing, and when it runs again straight after a stop or a removal.
    /// Recovering a job left running continues its execution, because its live steps belong to it. Every release
    /// appends to and keeps the status history, so the generation survives a write by a release that does not know it.
    /// </remarks>
    long ExecutionGeneration()
    {
        var changes = State.StatusChanges;
        for (var position = changes.Count; position > 0; position--)
        {
            var status = changes[position - 1].Status;
            if (status is JobStatus.PreparingJob || ResumesExecution(status, position))
            {
                return position;
            }
        }
        return 0;
    }

    bool ResumesExecution(JobStatus status, int position) =>
        status is JobStatus.Running && position > 1 && State.StatusChanges[position - 2].Status is JobStatus.Stopped or JobStatus.Removing or JobStatus.CompletedWithFailures;

    bool StoppedStepsPredateLastRunning()
    {
        var statuses = State.StatusChanges.Select(change => change.Status).ToList();
        var lastStopped = statuses.LastIndexOf(JobStatus.Stopped);
        return lastStopped >= 0 && statuses.LastIndexOf(JobStatus.Running) > lastStopped && State.Progress.StoppedSteps == 0;
    }

    void StatusChanged(JobStatus status, Exception? exception = null)
    {
        State.StatusChanges.Add(new()
        {
            Status = status,
            Occurred = DateTimeOffset.UtcNow,
            ExceptionStackTrace = exception?.StackTrace ?? string.Empty,
            ExceptionMessages = exception?.GetAllMessages() ?? []
        });
        State.Status = status;

        // A new status is a new stop or no stop at all; either way no stopped hook has run for it yet.
        State.StopFinalized = false;

        // Only a running job is watched; the watchdog checks the status again whenever it ticks.
        if (status is JobStatus.Running)
        {
            EnsureWatchdog(WatchdogInterval);
        }
        else
        {
            DisposeWatchdog();
        }
    }
}
