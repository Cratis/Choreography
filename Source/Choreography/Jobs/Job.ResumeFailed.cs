// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using StoredStepError = Cratis.Choreography.Storage.Jobs.JobStepError;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    bool IsRunningFromFailedCheckpoint => State.Status is JobStatus.Running &&
        State.StatusChanges.Count > 1 && State.StatusChanges[^2].Status is JobStatus.Failed;

    /// <inheritdoc/>
    public async Task<Result<ResumeJobSuccess, ResumeJobError>> ResumeFailed()
    {
        using var scope = _logger.BeginJobScope(JobId, JobKey);
        try
        {
            if (CannotResumeFailed() is { } refusal)
            {
                return Result.Failed<ResumeJobSuccess, ResumeJobError>(refusal);
            }

            switch (await Admit(State.Request, "Resume"))
            {
                case Admission.Refused:
                    return Result.Failed<ResumeJobSuccess, ResumeJobError>(CannotResumeJobError.NotAdmitted);
                case Admission.Failed:
                    return Result.Failed<ResumeJobSuccess, ResumeJobError>(CannotResumeJobError.Unknown);
            }

            var reopened = await WriteOrUndo(() => StatusChanged(JobStatus.Running), reopensTerminal: JobStatus.Failed);
            if (reopened.TryGetException(out var exception))
            {
                _logger.Failed(exception);
                DeactivateOnIdleDuringShutdown();
                return Result.Failed<ResumeJobSuccess, ResumeJobError>(CannotResumeJobError.JobCannotBeResumed);
            }

            return await AnswerResumeFromStatus() ?? Result.Failed<ResumeJobSuccess, ResumeJobError>(CannotResumeJobError.JobCannotBeResumed);
        }
        catch (Exception exception)
        {
            _logger.Failed(exception);
            return Result.Failed<ResumeJobSuccess, ResumeJobError>(CannotResumeJobError.Unknown);
        }
    }

    CannotResumeJobError? CannotResumeFailed() => State.Status switch
    {
        not JobStatus.Failed => CannotResumeJobError.NotFailed,
        _ when !JobIsPrepared() || State.ExecutionId is null => CannotResumeJobError.JobIsNotPrepared,
        _ when _completionRetryTimer is not null => CannotResumeJobError.JobCannotBeResumed,
        _ => null
    };

    /// <summary>
    /// Determines whether a resumed checkpoint's dispatch still has no definitive outcome. A missing or completed
    /// step whose reply was lost may still have a success report queued.
    /// </summary>
    /// <param name="id">The identity of the dispatched step.</param>
    /// <param name="result">The reply from the step, if any.</param>
    /// <param name="exception">The failure to receive a reply, if any.</param>
    /// <returns>True if recovery must keep the step's window slot and reconcile the same attempt.</returns>
    bool IsUncertainCheckpointDispatch(JobStepId id, Result<StartJobStepError> result, Exception? exception)
    {
        if (!IsRunningFromFailedCheckpoint)
        {
            return false;
        }
        if (exception is not null)
        {
            return true;
        }
        return result.TryGetError(out var error) &&
            (error is StartJobStepError.Unknown || (_resumeStartFailures.Contains(id) && IsUnconfirmedCheckpointReply(id, error)));
    }

    bool IsUnconfirmedCheckpointReply(JobStepId stepId, StartJobStepError error) => error switch
    {
        StartJobStepError.NotPrepared or StartJobStepError.Completed => true,

        // The earlier attempt may still be delivering its failure, not running the requested retry.
        StartJobStepError.AlreadyStarted => _attemptsToRun.ContainsKey(stepId),
        _ => false
    };

    async Task ReconcileUncertainCheckpointDispatches()
    {
        if (!IsRunningFromFailedCheckpoint)
        {
            return;
        }

        foreach (var stepId in _resumeStartFailures.ToArray())
        {
            await ReconcileUncertainCheckpointDispatch(stepId);
        }
    }

    async Task ReconcileUncertainCheckpointDispatch(JobStepId stepId)
    {
        var stored = await Storage.JobSteps.Read<JobStepState>(JobId, stepId);
        stored.RethrowError();
        if (stored.TryGetResult(out var step))
        {
            if (RetryAttemptWasPersisted(stepId, step))
            {
                _resumeStartFailures.Remove(stepId);
            }
            return;
        }
        if (stored.AsT1 == StoredStepError.NotFound && await HasCheckpointSuccessMarker(stepId))
        {
            await CountCheckpointSuccess(stepId);
        }
    }

    bool RetryAttemptWasPersisted(JobStepId stepId, JobStepState step) =>
        _attemptsToRun.TryGetValue(stepId, out var attempt) && step.Attempt == attempt &&
        step.ExecutionStamp == State.ExecutionId &&
        step.Status is JobStepStatus.Scheduled or JobStepStatus.Running or JobStepStatus.CompletedWithFailure or JobStepStatus.Failed;

    async Task<bool> HasCheckpointSuccessMarker(JobStepId stepId)
    {
        if (!HasSuccessEvidence || State.ExecutionId is not { } executionId || Storage.StepEvidence is not { } evidence)
        {
            return false;
        }

        var marker = await evidence.HasSucceeded(JobId, executionId, stepId);
        marker.RethrowError();
        return marker.TryGetResult(out var succeeded) && succeeded;
    }

    async Task CountCheckpointSuccess(JobStepId stepId)
    {
        var firstCount = !OutcomeWasCounted(stepId);
        if (firstCount)
        {
            OutcomeCounted(stepId);
            State.Progress.SuccessfulSteps++;
            CountStepOutcomeInStage(stepId, succeeded: true);
        }

        if ((firstCount || _stateMayBeUnsaved) && (await WriteState()).TryGetException(out _))
        {
            return;
        }

        // Evidence proves success but does not carry the application's result payload. Do not call the outcome hook.
        _attemptsToRun.Remove(stepId);
        await UnsubscribeJobStep(stepId);
        RemoveTrackedStep(stepId);
        LeaveWindow(stepId);
        await AdvanceStagesAfter(stepId);
    }
}
