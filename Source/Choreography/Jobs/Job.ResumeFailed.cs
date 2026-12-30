// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    bool _failedJobHasUndrainedSteps;

    bool IsRunningFromFailedCheckpoint => State.Status is JobStatus.Running &&
        (LastStatusesWere(JobStatus.Failed, JobStatus.Running) || LastStatusesWere(JobStatus.Failed, JobStatus.Stopped, JobStatus.Running));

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

            var reopened = await ReopenFailed();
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

    /// <summary>
    /// Reopens the failed job as Running, in a new execution generation when its steps were stopped after it failed.
    /// </summary>
    /// <returns>The outcome of the write.</returns>
    /// <remarks>
    /// Stopping a failed job leaves it Failed, so its history does not tell that the steps were stopped. Recording that
    /// stop here begins a new generation: a step still settling its old stop defers its start, and the report of that
    /// stop is not counted against the reopened job.
    /// </remarks>
    async Task<Catch> ReopenFailed()
    {
        if (!_failedJobHasUndrainedSteps && !await HasStoppedSteps())
        {
            return await WriteOrUndo(() => StatusChanged(JobStatus.Running), reopensTerminal: JobStatus.Failed);
        }

        var (stoppedSteps, stopsCounted) = (State.Progress.StoppedSteps, State.StoppedStepsCounted);
        var reopened = await WriteOrUndo(
            () =>
            {
                ForgetCountedStops();
                StatusChanged(JobStatus.Stopped);
                StatusChanged(JobStatus.Running);
            },
            reopensTerminal: JobStatus.Failed);
        if (reopened.TryGetException(out _))
        {
            (State.Progress.StoppedSteps, State.StoppedStepsCounted) = (stoppedSteps, stopsCounted);
            return reopened;
        }
        _failedJobHasUndrainedSteps = false;
        return reopened;
    }

    async Task<bool> HasStoppedSteps()
    {
        var stopped = await GetStepsOfThisExecution(JobStepStatus.Stopped);
        stopped.RethrowError();
        return stopped.AsT0.Count > 0;
    }

    bool LastStatusesWere(params JobStatus[] statuses) =>
        State.StatusChanges.Count >= statuses.Length &&
        State.StatusChanges.Skip(State.StatusChanges.Count - statuses.Length).Select(change => change.Status).SequenceEqual(statuses);

    CannotResumeJobError? CannotResumeFailed() => State.Status switch
    {
        not JobStatus.Failed => CannotResumeJobError.NotFailed,
        _ when !JobIsPrepared() || State.ExecutionId is null => CannotResumeJobError.JobIsNotPrepared,
        _ when _completionRetryTimer is not null || FailedBeforeDispatchCompleted() => CannotResumeJobError.JobCannotBeResumed,
        _ => null
    };

    /// <summary>
    /// Checks whether the job failed before it could be reopened as Running without repeating dispatch initialization.
    /// </summary>
    /// <returns>Whether the last non-terminal status was during startup.</returns>
    bool FailedBeforeDispatchCompleted() =>
        State.StatusChanges.LastOrDefault(change => change.Status is not
            (JobStatus.Failed or JobStatus.CompletedSuccessfully or JobStatus.CompletedWithFailures))?.Status
            is JobStatus.PreparingJob or JobStatus.PreparingSteps or JobStatus.StartingSteps;
}
