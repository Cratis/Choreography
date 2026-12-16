// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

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
    bool IsUncertainCheckpointDispatch(JobStepId id, Result<StartJobStepError> result, Exception? exception) =>
        IsRunningFromFailedCheckpoint &&
        (exception is not null || (result.TryGetError(out var error) &&
            (error is StartJobStepError.Unknown ||
                (_resumeStartFailures.Contains(id) && error is StartJobStepError.NotPrepared or StartJobStepError.Completed))));
}
