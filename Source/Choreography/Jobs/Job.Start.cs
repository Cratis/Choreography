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

        // Scheduled steps are persisted before dispatch. Any step of this execution, including an unstamped step
        // whose owner is unknown, may already have run.
        var storedSteps = await CountStoredStepsForRestart();
        if (!storedSteps.TryGetResult(out var count))
        {
            return StartJobError.Unknown;
        }
        if (count > 0)
        {
            return StartJobError.StepsMayHaveRun;
        }

        var reopened = await ReopenStoredExecution(request);
        if (!reopened.IsSuccess)
        {
            return reopened;
        }

        _jobStepGrains = null;
        return await StartPreparedJob(request);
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

        InitializeExecution(request);

        // The execution begins here; its steps carry this change's position, so none may start unless it is durable.
        if (!await TryWriteStatusChanged(JobStatus.PreparingJob))
        {
            return StartJobError.Unknown;
        }

        return await StartPreparedJob(request);
    }

    Task<Catch<int>> CountStoredStepsForRestart() => State.ExecutionId is { } executionId
        ? Storage.JobSteps.CountForExecution(JobId, executionId)
        : Storage.JobSteps.CountForJob(JobId, Enum.GetValues<JobStepStatus>());

    async Task<Result<StartJobError>> ReopenStoredExecution(TRequest request)
    {
        var storedJob = await Storage.Jobs.GetJob(JobId);
        if (storedJob.TryGetException(out var exception))
        {
            _logger.FailedWritingState(exception);
            return StartJobError.Unknown;
        }

        if (!storedJob.TryGetResult(out var failed) || !IsCurrentFailedExecution(failed))
        {
            return StartJobError.RestartConflict;
        }

        if (await AnswerStartFromAdmission(request) is { } notAdmitted)
        {
            return notAdmitted;
        }

        return await ReopenFailed(request, failed.ExecutionId);
    }

    bool IsCurrentFailedExecution(Storage.Jobs.JobState job) =>
        job.Status is JobStatus.Failed && job.ExecutionId == State.ExecutionId;

    async Task<Result<StartJobError>> ReopenFailed(TRequest request, Guid? expectedExecutionId)
    {
        var previous = (State.Status, State.StopFinalized, State.Created, State.ExecutionId, State.Request,
            State.Details, State.Progress, State.StepPlan, State.HasStoredStepPlan);
        var statusCount = State.StatusChanges.Count;
        InitializeExecution(request);
        State.Progress = new();
        State.StepPlan = null;
        State.HasStoredStepPlan = false;
        _logger.ChangingStatus(JobStatus.PreparingJob);
        StatusChanged(JobStatus.PreparingJob);

        var reopened = await TryReplaceFailedExecution(expectedExecutionId);
        if (reopened.TryGetResult(out var replaced) && replaced)
        {
            _stateMayBeUnsaved = false;
            ClearStepNotificationRetries();
            return Result<StartJobError>.Success();
        }

        // Without a confirmed replacement, do not leave a new execution in memory or write over storage.
        (State.Status, State.StopFinalized, State.Created, State.ExecutionId, State.Request,
            State.Details, State.Progress, State.StepPlan, State.HasStoredStepPlan) = previous;
        State.StatusChanges.RemoveAt(statusCount);
        if (reopened.TryGetException(out _))
        {
            DeactivateOnIdleDuringShutdown();
            return StartJobError.Unknown;
        }

        return StartJobError.RestartConflict;
    }

    async Task<Catch<bool>> TryReplaceFailedExecution(Guid? expectedExecutionId)
    {
        Catch<bool> replaced;
        try
        {
            replaced = await Storage.Jobs.TryReopenFailed(JobId, expectedExecutionId, State);
        }
        catch (Exception exception)
        {
            replaced = exception;
        }

        if (!replaced.TryGetException(out var failure))
        {
            return replaced;
        }

        _logger.FailedWritingState(failure);
        try
        {
            // The write may have committed even though its acknowledgement was lost.
            var stored = await Storage.Jobs.GetJob(JobId);
            if (stored.TryGetResult(out var job) && job.ExecutionId == State.ExecutionId)
            {
                return true;
            }
        }
        catch (Exception exception)
        {
            _logger.FailedWritingState(exception);
        }

        return replaced;
    }

    void InitializeExecution(TRequest request)
    {
        State.Created = DateTimeOffset.UtcNow;
        State.ExecutionId = Guid.NewGuid();
        State.Request = request;
        State.Details = GetJobDetails();
    }

    async Task<Result<StartJobError>> StartPreparedJob(TRequest request)
    {
        if (StartStepsInBackground)
        {
            ScheduleStartOfSteps(request);
            return Result<StartJobError>.Success();
        }

        return await PrepareAndStartRunningAllStepsAndHandleFailureToPrepare(request);
    }
}
