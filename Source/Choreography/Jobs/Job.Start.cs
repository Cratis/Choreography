// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    /// <inheritdoc/>
    public async Task<Result<StartJobError>> Restart()
    {
        using var scope = _logger.BeginJobScope(JobId, JobKey);
        if (State.Status is not JobStatus.Failed)
        {
            return StartJobError.NotFailed;
        }

        // A completion that is still being finalized would clear the state of the new execution once it persists.
        if (_completionRetryTimer is not null)
        {
            return StartJobError.CompletionPending;
        }

        // Steps only start once the job has entered StartingSteps, so a job that never did has run none of them.
        if (JobIsPrepared() || State.Request is not TRequest request)
        {
            return JobIsPrepared() ? StartJobError.StepsMayHaveRun : StartJobError.Unknown;
        }

        // Scheduled steps are persisted before they are dispatched, so a stored step in any status may already have run.
        // Only a job that failed before preparing any step is safe to start again.
        var storedSteps = await Storage.JobSteps.CountForJob(JobId, Enum.GetValues<JobStepStatus>());
        if (!storedSteps.TryGetResult(out var count))
        {
            return StartJobError.Unknown;
        }
        if (count > 0)
        {
            return StartJobError.StepsMayHaveRun;
        }

        var progress = State.Progress;
        var stepPlan = State.StepPlan;
        var hasStoredStepPlan = State.HasStoredStepPlan;
        _jobStepGrains = null;
        State.Progress = new();
        State.StepPlan = null;
        State.HasStoredStepPlan = false;
        var started = await BeginStart(request);
        if (started.TryGetError(out var error) && error is StartJobError.NotAdmitted)
        {
            // A refused restart leaves the failed job as it was.
            State.Progress = progress;
            State.StepPlan = stepPlan;
            State.HasStoredStepPlan = hasStoredStepPlan;
        }

        return started;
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

    async Task<Result<StartJobError>> BeginStart(TRequest request)
    {
        // Nothing is changed or written before the owner has been asked: a refused job leaves no trace.
        if (await AnswerStartFromAdmission(request) is { } notAdmitted)
        {
            return notAdmitted;
        }

        State.Created = DateTimeOffset.UtcNow;
        State.Request = request;
        State.Details = GetJobDetails();

        // The execution begins here; its steps carry this change's position, so none may start unless it is durable.
        if (!await TryWriteStatusChanged(JobStatus.PreparingJob))
        {
            return StartJobError.Unknown;
        }

        if (StartStepsInBackground)
        {
            ScheduleStartOfSteps(request);
            return Result<StartJobError>.Success();
        }

        return await PrepareAndStartRunningAllStepsAndHandleFailureToPrepare(request);
    }
}
