// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    bool _failedJobHasUndrainedSteps;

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

            // A step still stopping would report its stop to the reopened job, which would count it as stopped for good.
            if (_failedJobHasUndrainedSteps &&
                await DrainStepsOfFailedJob(BoundedByResponseTimeout(StepStopTimeout), Stopwatch.StartNew()) is not JobDrainStatus.Completed)
            {
                return Result.Failed<ResumeJobSuccess, ResumeJobError>(CannotResumeJobError.JobCannotBeResumed);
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
