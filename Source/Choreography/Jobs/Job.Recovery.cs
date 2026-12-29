// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    /// <summary>
    /// The tracked steps whose last start or retry threw, so it is not known whether the step took it. Such a step keeps
    /// its place in the window and its subscription, and the job sends the same attempt again until the step answers.
    /// </summary>
    readonly HashSet<JobStepId> _uncertainDispatches = [];

    bool IsRunningAfterAStop => State.Status is JobStatus.Running && StoppedStepsPredateLastRunning();

    static bool IsAlreadyStarted(Result<StartJobStepError> result) =>
        result.TryGetError(out var error) && error is StartJobStepError.AlreadyStarted;

    static ResumeJobSuccess GetResumeSuccess(bool reportAlreadyRunning, int stepCount, bool allLive) =>
        reportAlreadyRunning && stepCount > 0 && allLive
            ? ResumeJobSuccess.JobAlreadyRunning
            : ResumeJobSuccess.Success;

    async Task<bool> TryRunResumeHook(JobProgress? stoppedProgress, IList<JobStepId> stopsCounted, IList<JobStepId> outcomesRecorded)
    {
        try
        {
            // Running must already be durable: consumers may adopt this job from their own replay entry without
            // recursively resuming the job whose hook is waiting on them.
            await RunResumeHook();
            await RunDispatchHook(initializationMayBeIncomplete: false);
            return true;
        }
        catch (Exception exception)
        {
            _logger.Failed(exception);
            if (stoppedProgress is not null)
            {
                State.Progress = stoppedProgress;
                State.StoppedStepsCounted = stopsCounted;
                State.CompletedStepsCounted = outcomesRecorded;
                if (!(await WriteStatusChanged(JobStatus.Stopped, exception)).IsSuccess)
                {
                    // Compensation may or may not be durable. Do not let restored counters serve a persisted
                    // Running execution; the next activation must recover whichever write reached storage.
                    DeactivateOnIdleDuringShutdown();
                }
                else
                {
                    await RunStoppedHookAfterRejectedResume();
                }
            }
            return false;
        }
    }

    async Task<Result<ResumeJobSuccess, ResumeJobError>> ResumeInterruptedSteps()
    {
        if (!JobIsPrepared())
        {
            return Result.Failed<ResumeJobSuccess, ResumeJobError>(CannotResumeJobError.JobIsNotPrepared);
        }

        // Stopping a failed job stops its steps without a stop in the job's own history.
        var restartStoppedSteps = IsRunningAfterAStop || (IsRunningFromFailedCheckpoint && State.Progress.StoppedSteps == 0);
        var resumable = !_hasLiveStepTracking && restartStoppedSteps
            ? await GetIdAndGrainReferenceForNonCompletedJobSteps()
            : await GetIdAndGrainReferenceJobSteps(JobStepStatus.Scheduled, JobStepStatus.Running, JobStepStatus.Unknown);
        if (DispatchIsJournaled)
        {
            await RestoreJournaledRetryTracking(resumable);
            _jobStepGrains ??= new(resumable);
            await ReconcileDispatchJournal();
            if (State.Status is not JobStatus.Running)
            {
                return ResumeJobSuccess.JobIsCompleted;
            }
            foreach (var stepId in resumable.Keys.Where(id => _pendingRetries.ContainsKey(id) || !_jobStepGrains.ContainsKey(id)).ToList())
            {
                resumable.Remove(stepId);
            }
        }
        if (IsRunningFromFailedCheckpoint)
        {
            foreach (var stepId in resumable.Keys.Where(OutcomeWasCounted).ToList())
            {
                resumable.Remove(stepId);
            }
        }
        if (_hasLiveStepTracking)
        {
            // Storage and outcome delivery are not atomic: success deletes storage before its report,
            // failure reports before moving storage. Only this activation knows which reports it accepted.
            await RestoreStoppedStepsToLiveTracking(resumable, restartStoppedSteps);
            var tracked = StepsInCurrentStage().Where(step => resumable.ContainsKey(step.Key))
                .ToDictionary(step => step.Key, step => step.Value);
            await RunResumeHook();
            await RunDispatchHook(initializationMayBeIncomplete: false);
            return await ResumeCurrentStage(tracked, reportAlreadyRunning: _hasDispatchedSteps);
        }

        // Reconstruct a cold activation from durable state. A surviving step can still have an outcome queued
        // behind this resume; outcome handlers must ignore it if reconstruction finalizes or clears the job.
        if (restartStoppedSteps)
        {
            _logger.RestartingStepsStoppedBeforeLastResume();
        }
        _jobStepGrains = DispatchIsJournaled ? _jobStepGrains ?? resumable : resumable;
        if (DispatchIsJournaled && resumable.Count == 0 && !State.Progress.IsCompleted)
        {
            return ResumeJobSuccess.Success;
        }
        if (_jobStepGrains.Count == 0)
        {
            // One read of every step answers both questions: is anything stopped, and what is the progress.
            var all = await GetStepsOfThisExecution();
            all.RethrowError();
            var steps = all.AsT0;
            if (steps.Any(step => step.Status is JobStepStatus.Stopped))
            {
                return Result.Failed<ResumeJobSuccess, ResumeJobError>(CannotResumeJobError.JobCannotBeResumed);
            }
            await ReconcileProgressFromJobSteps(preloaded: steps);
            return await FinalizeInsteadOfResuming();
        }
        if (await PrepareStagesForResume())
        {
            return await FinalizeInsteadOfResuming();
        }

        await RunResumeHook();
        await RunDispatchHook(initializationMayBeIncomplete: false);
        return await ResumeCurrentStage(StepsInCurrentStage(), reportAlreadyRunning: _hasDispatchedSteps);
    }

    async Task RestoreStoppedStepsToLiveTracking(Dictionary<JobStepId, IJobStep> resumable, bool restartStoppedSteps)
    {
        if (!restartStoppedSteps)
        {
            return;
        }

        // A counted stop may have removed its step from tracking before the rejected resume. Restore only
        // old stopped work, never an accepted terminal outcome or a step waiting for its pending retry.
        var stopped = await GetIdAndGrainReferenceJobSteps(JobStepStatus.Stopped);
        _jobStepGrains ??= [];
        foreach (var step in stopped.Where(step => !OutcomeWasCounted(step.Key) && !_pendingRetries.ContainsKey(step.Key)))
        {
            _jobStepGrains.TryAdd(step.Key, step.Value);
            resumable[step.Key] = _jobStepGrains[step.Key];
            LeaveWindow(step.Key);
        }
    }

    async Task<Result<ResumeJobSuccess, ResumeJobError>> ResumeCurrentStage(Dictionary<JobStepId, IJobStep> steps, bool reportAlreadyRunning)
    {
        // Recovery can add tracked steps (including already-running ones found by the watchdog) in place.
        _stepWindow = null;
        await EnsureDispatchHook();
        _hasDispatchedSteps = true;
        _hasLiveStepTracking = true;

        // Replaying the current attempt can restore a durable retry decision. Only its timer can send the next attempt.
        steps = SelectWindow(ExcludeJournaledRetries(steps));
        var failedSteps = new List<JobStepId>();
        var allLive = true;
        foreach (var chunk in steps.Chunk(MaxConcurrentJobStepStartups))
        {
            (JobStepId Id, Result<StartJobStepError> Result, Exception? Exception)[] results;
            using (JobExecutionGeneration.Carry(ExecutionGeneration()))
            {
                results = await Task.WhenAll(chunk.Select(step => TryStartJobStep(step.Key, step.Value, this.GetGrainId())));
            }
            foreach (var (id, result, exception) in results)
            {
                allLive &= IsAlreadyStarted(result);
                if (exception is not null)
                {
                    _logger.FailedStartingJobStep(exception, id);
                    _uncertainDispatches.Add(id);
                    failedSteps.Add(id);

                    // Dispatch may have reached the step despite the exception; it must still hear a stop or removal.
                    await TrySubscribeJobStep(id, steps[id]);
                    continue;
                }

                if (DispatchIsJournaled && result.TryGetError(out var startError) && startError is not StartJobStepError.AlreadyStarted)
                {
                    // A refused or completed start RPC is not itself proof of the work outcome.
                    // Only the current dispatch record can release the window slot or count a failure.
                    _uncertainDispatches.Add(id);
                    await TrySubscribeJobStep(id, steps[id]);
                    failedSteps.Add(id);
                    continue;
                }

                // An explicit answer is no longer an uncertain dispatch, including a refusal that must not be retried.
                _uncertainDispatches.Remove(id);
                if (await HandleResumeJobStepResult(id, result, steps[id]))
                {
                    failedSteps.Add(id);
                }
            }
        }

        if (failedSteps.Count > 0)
        {
            return Result<ResumeJobSuccess, ResumeJobError>.Failed(new FailedResumingJobSteps(failedSteps));
        }
        return GetResumeSuccess(reportAlreadyRunning, steps.Count, allLive);
    }

    Dictionary<JobStepId, IJobStep> ExcludeJournaledRetries(Dictionary<JobStepId, IJobStep> steps) =>
        DispatchIsJournaled && _pendingRetries.Count > 0
            ? steps.Where(step => !_pendingRetries.ContainsKey(step.Key)).ToDictionary()
            : steps;
}
