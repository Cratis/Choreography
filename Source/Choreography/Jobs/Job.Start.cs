// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    /// <summary>
    /// Refuses a start that the job's status rules out.
    /// </summary>
    /// <returns>The refusal, or null when the status allows the start.</returns>
    Result<StartJobError>? StartRefusedByState()
    {
        if (State.Status is JobStatus.Failed)
        {
            return StartJobError.Unknown;
        }
        if (State.Status is JobStatus.CompletedSuccessfully or JobStatus.CompletedWithFailures)
        {
            return StartJobError.AlreadyCompleted;
        }
        if (JobIsPrepared() || State.Status is JobStatus.PreparingJob or JobStatus.PreparingSteps)
        {
            return StartJobError.AlreadyBeenPrepared;
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<Result<StartJobError>> Restart()
    {
        using var scope = _logger.BeginJobScope(JobId, JobKey);
        if (State.Status is not JobStatus.Failed)
        {
            return StartJobError.NotFailed;
        }

        // Steps only start once the job has entered StartingSteps, so a job that never did has run none of them.
        if (JobIsPrepared() || State.Request is not TRequest request)
        {
            return JobIsPrepared() ? StartJobError.StepsMayHaveRun : StartJobError.Unknown;
        }

        var ranOrProgressed = await Storage.JobSteps.CountForJob(
            JobId,
            JobStepStatus.Running,
            JobStepStatus.CompletedSuccessfully,
            JobStepStatus.CompletedWithFailure,
            JobStepStatus.Stopped,
            JobStepStatus.Failed,
            JobStepStatus.Removing,
            JobStepStatus.Unreachable);
        if (!ranOrProgressed.TryGetResult(out var count))
        {
            return StartJobError.Unknown;
        }
        if (count > 0)
        {
            return StartJobError.StepsMayHaveRun;
        }

        // Steps that were prepared but never started carry nothing to keep, and the new attempt prepares its own.
        if ((await Storage.JobSteps.RemoveAllForJob(JobId)).TryGetException(out _))
        {
            return StartJobError.Unknown;
        }

        _jobStepGrains = null;
        State.Progress = new();
        State.StepPlan = null;
        State.HasStoredStepPlan = false;
        return await BeginStart(request);
    }

    /// <summary>
    /// Asks whether the job may start.
    /// </summary>
    /// <param name="request">The request the job starts with.</param>
    /// <returns>The refusal or failure, or null when the job is admitted.</returns>
    async Task<Result<StartJobError>?> AnswerStartFromAdmission(TRequest request)
    {
        switch (await Admit(request, "Start"))
        {
            case Admission.Refused:
                if (ExecutionGeneration() == 0)
                {
                    DeactivateOnIdleDuringShutdown();
                }

                return StartJobError.NotAdmitted;
            case Admission.Failed:
                return StartJobError.Unknown;
        }

        return null;
    }
}
