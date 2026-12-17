// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Reflection;
using Cratis.Choreography.Jobs.Placement;
using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Cratis.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    bool? _hasCustomOutcomeStateHooks;

    int MaxConcurrentJobStepStartups =>
        Math.Max(1, ServiceProvider.GetService<IOptions<JobsOptions>>()?.Value?.MaxConcurrentStepStarts ?? new JobsOptions().MaxConcurrentStepStarts);

    /// <inheritdoc/>
    public async Task<Result<JobError>> OnStepSucceeded(JobStepId stepId, JobStepResult result)
    {
        using var scope = _logger.BeginJobScope(JobId, JobKey);
        var dispatch = JobStepDispatchIdentity.Take();
        if (DispatchIsJournaled || dispatch is not null)
        {
            return await AcceptJournaledReport(stepId, dispatch, JobStepDispatchOutcome.Succeeded, result);
        }
        var (ignored, attempt, _, unsaved) = await IgnoreStepOutcome(stepId, stopped: false);
        if (unsaved is { } error)
        {
            return error;
        }
        if (ignored)
        {
            return Result.Success<JobError>();
        }
        _logger.StepSuccessfullyCompleted(stepId);
        UncountStopDuringRemoval(stepId);
        var countedIdAdded = OutcomeCounted(stepId);
        _acceptedOutcomes.Add((stepId, attempt));
        _attemptsToRun.Remove(stepId);
        State.Progress.SuccessfulSteps++;
        CountStepOutcomeInStage(stepId, succeeded: true);
        return await PerformStepEventHandling(stepId, result, countedIdAdded: countedIdAdded);
    }

    /// <inheritdoc/>
    public async Task<Result<JobError>> OnStepStopped(JobStepId stepId, JobStepResult jobStepResult)
    {
        using var scope = _logger.BeginJobScope(JobId, JobKey);
        var (ignored, _, ofEarlierExecution, unsaved) = await IgnoreStepOutcome(stepId, stopped: true);
        if (unsaved is { } error)
        {
            return error;
        }
        if (ignored)
        {
            return Result.Success<JobError>();
        }
        if (!CountStop(stepId))
        {
            _logger.IgnoringStopAlreadyCounted(stepId);
            return State.Status is JobStatus.Removing
                ? await FinishRemovalForCountedStop(stepId)
                : Result.Success<JobError>();
        }
        _logger.StepStopped(stepId);
        var removalNotice = ofEarlierExecution ? RemovalNoticeForCurrentRun(stepId) : null;
        var result = await PerformStepEventHandling(stepId, jobStepResult, stopDuringRemoval: State.Status is JobStatus.Removing);
        await SendRemovalNotice(removalNotice);
        return result;
    }

    /// <inheritdoc/>
    public async Task<Result<JobError>> OnStepFailed(JobStepId stepId, JobStepResult jobStepResult)
    {
        using var scope = _logger.BeginJobScope(JobId, JobKey);
        var dispatch = JobStepDispatchIdentity.Take();
        if (DispatchIsJournaled || dispatch is not null)
        {
            return await AcceptJournaledReport(stepId, dispatch, JobStepDispatchOutcome.Failed, jobStepResult);
        }
        var (ignored, attempt, _, unsaved) = await IgnoreStepOutcome(stepId, stopped: false);
        if (unsaved is { } error)
        {
            return error;
        }
        if (ignored)
        {
            return Result.Success<JobError>();
        }

        return await AcceptStepFailure(stepId, attempt, jobStepResult);
    }

    /// <summary>
    /// Called when a step has completed successfully, completed with failure or stopped.
    /// </summary>
    /// <param name="jobStepId"><see cref="JobStepId"/> for the step.</param>
    /// <param name="result"><see cref="JobStepResult"/> for the step.</param>
    /// <returns>Awaitable task.</returns>
    protected virtual Task OnStepCompletedOrStopped(JobStepId jobStepId, JobStepResult result) => Task.CompletedTask;

    /// <summary>
    /// Create a new <see cref="IJobStep"/>.
    /// </summary>
    /// <param name="request">The request associated with the step.</param>
    /// <typeparam name="TJobStep">The type of job step to create.</typeparam>
    /// <returns>A new instance of the job step.</returns>
    protected JobStepDetails CreateStep<TJobStep>(object request)
        where TJobStep : IJobStep
    {
        var jobStepId = JobStepId.New();
        var jobId = this.GetPrimaryKey(out var keyExtension);
        var jobKey = (JobKey)keyExtension!;
        var jobStepType = typeof(TJobStep)
            .AllBaseAndImplementingTypes()
            .First(
                _ => _.IsGenericType && _.GetGenericTypeDefinition() == typeof(IJobStep<,,>));
        var resultType = jobStepType.GetGenericArguments()[1];
        return new(
            typeof(TJobStep),
            jobStepId,
            new(jobId, jobKey.Scope, jobKey.Namespace),
            request,
            resultType);
    }

    /// <summary>
    /// Start the job.
    /// </summary>
    /// <param name="request">The request associated with the job.</param>
    /// <returns>Collection of <see cref="JobStepDetails"/> .</returns>
    protected abstract Task<IImmutableList<JobStepDetails>> PrepareSteps(TRequest request);

    static bool PreparationWasIncomplete(Result<bool, OneOf.Types.None> result) => result.TryGetResult(out var allPrepared) && !allPrepared;

    static StartJobError GetFailedStartError(int failedSteps, int totalSteps, int stepsLeftWaiting) =>
        failedSteps == totalSteps && stepsLeftWaiting == 0
            ? StartJobError.AllJobStepsFailedStarting
            : StartJobError.FailedStartingSomeJobSteps;

    async Task<Result<JobError>> PerformStepEventHandling(
        JobStepId stepId,
        JobStepResult jobStepResult,
        bool stopDuringRemoval = false,
        bool countedIdAdded = false)
    {
        _hasLiveStepTracking = true;
        try
        {
            var ordinary = IsOrdinaryStepOutcome();
            var written = await WriteState(ordinary && countedIdAdded && !_stateMayBeUnsaved ? () => SaveCountedOutcome(stepId) : null);
            var handleCompletedStepResult = await HandleJobStepCompletedOrStopped(stepId, jobStepResult, ordinary && written.IsSuccess);
            if (handleCompletedStepResult.TryGetError(out var error))
            {
                _logger.FailedHandlingCompletedJobStep(stepId, error);
                return Result.Failed(error);
            }

            // A removing step deletes itself once its stop is acknowledged, so the acknowledgement must mean the stop
            // is saved: otherwise the step reports again, and the job saves it then.
            if (StopMustBeSavedBeforeRemoval(stopDuringRemoval, written))
            {
                _logger.StopNotSavedWhileRemoving(stepId);
                return JobError.PersistStateError;
            }
            return Result.Success<JobError>();
        }
        catch (Exception ex)
        {
            _logger.Failed(ex);
            return JobError.UnknownError;
        }
    }

    bool StopMustBeSavedBeforeRemoval(bool stopDuringRemoval, Catch written) =>
        stopDuringRemoval && written.TryGetException(out _) && State.Status is JobStatus.Removing && JobIsPrepared();

    bool IsOrdinaryStepOutcome() =>
        State.Status is JobStatus.Running && !State.DrainPending &&
        State.Progress is { Stages.Count: 0, IsCompleted: false, IsStopped: false } &&
        !(_hasCustomOutcomeStateHooks ??= HasCustomOutcomeStateHooks());

    /// <summary>
    /// Detects overrides that can mutate application-owned state in ways that inspecting the framework fields would miss.
    /// </summary>
    /// <returns>Whether to retain full saves for this job type.</returns>
    bool HasCustomOutcomeStateHooks() => GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
        .Any(method => method.DeclaringType != typeof(Job<TRequest, TJobState>) &&
            (method.Name.Equals(nameof(OnStepCompletedOrStopped), StringComparison.Ordinal) ||
             method.Name.Equals(nameof(ShouldRetryStep), StringComparison.Ordinal) ||
             method.Name.Equals(nameof(OnBeforeResumingJobSteps), StringComparison.Ordinal) ||
             method.Name.Equals(nameof(OnBeforeDispatchingJobSteps), StringComparison.Ordinal) ||
             method.Name.Equals(nameof(OnActivateAsync), StringComparison.Ordinal) ||
             method.Name.Equals($"get_{nameof(MaxActiveSteps)}", StringComparison.Ordinal) ||
             (method.Name.Equals(nameof(WriteStateAsync), StringComparison.Ordinal) && method.DeclaringType != method.GetBaseDefinition().DeclaringType)));

    async Task SaveCountedOutcome(JobStepId stepId)
    {
        // Keep the updated state in memory even on failure: the full-write recovery must include the ID and counters.
        State.Id = JobId;
        var saved = await Storage.Jobs.RecordCountedOutcome(JobId, stepId, State);
        if (saved.TryGetException(out var exception))
        {
            throw exception;
        }
        if (!saved.AsT0)
        {
            throw new InvalidOperationException("The job to update no longer exists.");
        }
    }

    async Task<Result<JobError>> HandleJobStepCompletedOrStopped(JobStepId stepId, JobStepResult result, bool stateAlreadySaved)
    {
        try
        {
            await OnStepCompletedOrStopped(stepId, result);

            // While a drain is pending only the drain settles a stopped job; a report merely counts its step. A removal
            // takes the drain over: it completes once every step has reported, and clearing the job ends the drain.
            if (State.DrainPending && State.Status is JobStatus.Stopped)
            {
                return Result.Success<JobError>();
            }
            await AdvanceStagesAfter(stepId);
            var handleCompletionResult = await HandleCompletion();
            return await HandleCompletionResult(handleCompletionResult, stateAlreadySaved);
        }
        catch (Exception ex)
        {
            _logger.Failed(ex);
            return JobError.UnknownError;
        }
        finally
        {
            try
            {
                if (_jobStepGrains?.ContainsKey(stepId) != true)
                {
                    _logger.CompletedJobStepIsNoLongerTracked(stepId);
                }

                // Subscription identity survives a lost tracking entry; no scan of the other steps is needed.
                await UnsubscribeJobStep(stepId);
            }
            finally
            {
                // An unsubscribe failure must not hand an accounted-for step back to recovery.
                RemoveTrackedStep(stepId);
                LeaveWindow(stepId);
            }

            // A step that reached its outcome leaves room for the next one.
            await FillWindow();
        }
    }

    async Task<Result<JobError>> HandleCompletionResult(Result<HandleCompletionSuccess, JobError> completionResult, bool stateAlreadySaved = false)
    {
        if (completionResult.TryGetError(out var handleCompletionError))
        {
            return handleCompletionError;
        }
        var needsToWriteState = completionResult.AsT0 switch
        {
            HandleCompletionSuccess.ClearedState or HandleCompletionSuccess.NotClearedState => false,
            _ => true
        };
        if (stateAlreadySaved || !needsToWriteState)
        {
            return Result<JobError>.Success();
        }
        var writeStateResult = await WriteState();
        return writeStateResult.Match(
            _ =>
            {
                DeactivateIfOnlyActivatedToFinalizeStop();
                return Result<JobError>.Success();
            },
            ex =>
            {
                _logger.FailedUpdatingStateAfterHandlingCompletion(ex);
                return JobError.PersistStateError;
            });
    }

    ReadOnlyDictionary<JobStepId, JobStepGrainAndRequest> CreateGrainsFromJobSteps(IImmutableList<JobStepDetails> jobSteps) =>
        jobSteps.ToDictionary(
            details => details.Id,
            details => new JobStepGrainAndRequest(GetJobStepGrain(details), details.Request)).AsReadOnly();

    /// <summary>
    /// Checks whether a step row belongs to the current execution. A reused job ID can still have rows of an earlier execution whose cleanup failed.
    /// </summary>
    /// <param name="step">The step row to check.</param>
    /// <returns>True when the row belongs to this execution or carries no stamp.</returns>
    bool BelongsToThisExecution(JobStepState step) =>
        State.ExecutionId is not { } current || step.ExecutionStamp is not { } stamp || stamp == current;

    async Task<Catch<IImmutableList<JobStepState>>> GetStepsOfThisExecution(params JobStepStatus[] statuses)
    {
        var steps = await Storage.JobSteps.GetForJob(JobId, statuses);
        return steps.TryGetException(out var exception)
            ? exception
            : Catch<IImmutableList<JobStepState>>.Success(steps.AsT0.RemoveAll(step => !BelongsToThisExecution(step)));
    }

    async Task<Dictionary<JobStepId, IJobStep>> GetIdAndGrainReferenceJobSteps(params JobStepStatus[] statuses)
    {
        var getJobSteps = await GetStepsOfThisExecution(statuses);
        getJobSteps.RethrowError();
        var jobSteps = getJobSteps.AsT0;
        TrackStagesOf(jobSteps);
        foreach (var jobStep in jobSteps.Where(_ => _.Status is JobStepStatus.Scheduled or JobStepStatus.Running))
        {
            // Steps that were running when the job was left stay in the window whatever its size.
            _inFlight.Add(jobStep.Id.JobStepId);
        }
        return jobSteps.ToDictionary(jobStep => jobStep.Id.JobStepId, GetJobStepGrain);
    }
    Task<Dictionary<JobStepId, IJobStep>> GetIdAndGrainReferenceForNonCompletedJobSteps() =>
        GetIdAndGrainReferenceJobSteps(JobStepStatus.Running, JobStepStatus.Scheduled, JobStepStatus.Unknown, JobStepStatus.Stopped);

    /// <summary>
    /// Recount the job's progress from the persisted state of its steps.
    /// </summary>
    /// <param name="countStopped">Whether stopped steps count as stopped, as they do when a stop settles, rather than as left to resume.</param>
    /// <param name="preloaded">The steps of this execution when the caller has already read them, which saves reading them again.</param>
    /// <returns>The steps the progress was recounted from, or null when they could not be read.</returns>
    /// <remarks>
    /// The progress is maintained by counting step outcomes as they are reported, so an outcome that never reached
    /// storage leaves it permanently short of the total and the job never finishes (#3944). The steps are the record
    /// of what actually happened, so they are what a stalled job's progress is rebuilt from.
    /// </remarks>
    async Task<IImmutableList<JobStepState>?> ReconcileProgressFromJobSteps(bool countStopped = false, IImmutableList<JobStepState>? preloaded = null)
    {
        var steps = preloaded;
        if (steps is null)
        {
            var getJobSteps = await GetStepsOfThisExecution();
            if (getJobSteps.TryGetException(out var exception))
            {
                _logger.FailedReconcilingProgressFromJobSteps(exception);
                return null;
            }

            steps = getJobSteps.AsT0;
        }

        if (DispatchIsJournaled)
        {
            // A cold drain may have stopped the row of a run whose terminal result was already journaled.
            CountStopsFrom(countStopped ? steps.Where(step => !OutcomeWasCounted(step.Id.JobStepId)) : []);
            TrackStagesOf(steps);
            return steps;
        }

        IReadOnlyList<JobStepEvidenceCount>? evidence = null;
        if (UsesSuccessEvidence)
        {
            // Success is what the evidence proves, so an uncertain read changes nothing and the caller sees "could not read".
            evidence = await ReadSuccessEvidence();
            if (evidence is null)
            {
                return null;
            }
            ApplySuccessEvidence(
                evidence,
                steps.Count(_ => _.Status is not JobStepStatus.CompletedSuccessfully),
                steps.Count(_ => _.Status is JobStepStatus.CompletedWithFailure or JobStepStatus.Failed),
                steps.Count(_ => _.Status is JobStepStatus.Unreachable));
        }
        else
        {
            State.Progress.TotalSteps = steps.Count;
            State.Progress.SuccessfulSteps = steps.Count(_ => _.Status is JobStepStatus.CompletedSuccessfully);
            State.Progress.FailedSteps = steps.Count(_ => _.Status is JobStepStatus.CompletedWithFailure or JobStepStatus.Failed);
            State.Progress.UnreachableSteps = steps.Count(_ => _.Status is JobStepStatus.Unreachable);
        }
        foreach (var step in steps.Where(step => IsDone(step.Status)))
        {
            OutcomeCounted(step.Id.JobStepId);
        }
        CountStopsFrom(countStopped ? steps : []);
        State.Progress.Stages = evidence is null
            ? JobStages.Reconcile(steps, State.Progress.Stages)
            : JobStages.Reconcile(steps, State.Progress.Stages, evidence);
        TrackStagesOf(steps);
        return steps;
    }

    IJobStep GetJobStepGrain(JobStepDetails details) => (GrainFactory.GetGrain(details.Type, details.Id, keyExtension: details.Key) as IJobStep)!;
    IJobStep GetJobStepGrain(JobStepState state) => (GrainFactory.GetGrain((Type)state.Type, state.Id.JobStepId, keyExtension: new JobStepKey(state.Id.JobId, JobKey.Scope, JobKey.Namespace)) as IJobStep)!;

    async Task<Result<StartJobError>> PrepareAndStartRunningAllSteps(TRequest request)
    {
        try
        {
            var grainId = this.GetGrainId();
            var steps = await PrepareSteps(request);
            PlanStages(steps);
            await PlaceStepPlan(SaveStepPlan(steps));
            if (steps.Count > 0)
            {
                var stepTypes = steps.Select(step => step.Type).Distinct().ToList();
                EnrollInDispatchJournal(stepTypes);
                await RecordSuccessEvidencePlan([.. steps.Select(step => (step.Id, step.Stage))], stepTypes);
            }
            State.Progress.TotalSteps = steps.Count;
            if (await WriteStatusChangedOrUndo(JobStatus.PreparingSteps) is { } notPersisted)
            {
                return await FailStart(notPersisted, StartJobError.Unknown);
            }
            if (steps.Count == 0)
            {
                _logger.NoJobStepsToStart();
                _ = HandleCompletionResult(await HandleCompletion());
                return StartJobError.NoJobStepsToStart;
            }

            _logger.PreparingJobSteps(steps.Count);
            return await PrepareAndStartAllJobSteps(grainId, steps);
        }
        catch (Exception ex)
        {
            _logger.ErrorPreparingJobSteps(ex);
            return await FailStart(ex, ex is JobStepRequestCannotRoundTrip ? StartJobError.InvalidStepPlan : StartJobError.Unknown);
        }
    }

    /// <summary>
    /// Marks a job whose start could not be persisted as failed, with the reason recorded and without its plan.
    /// </summary>
    /// <param name="reason">Why the start failed.</param>
    /// <param name="error">The error to answer the start with.</param>
    /// <returns>The failed result.</returns>
    /// <remarks>
    /// A stored plan is removed only once the failure is durable. If it cannot be written the job deactivates and
    /// the plan stays: the job document may still say it is preparing, and recovery then needs the plan.
    /// </remarks>
    async Task<Result<StartJobError>> FailStart(Exception reason, StartJobError error)
    {
        State.StepPlan = null;
        State.HasStoredStepPlan = false;
        if (!(await WriteStatusChanged(JobStatus.Failed, reason)).IsSuccess)
        {
            DeactivateOnIdleDuringShutdown();
        }
        return error;
    }

    async Task<Result<StartJobError>> PrepareAndStartAllJobSteps(GrainId grainId, IImmutableList<JobStepDetails> jobSteps)
    {
        using var scope = _logger.BeginJobScope(JobId, JobKey);
        var jobStepGrainAndRequests = CreateGrainsFromJobSteps(jobSteps);
        _jobStepGrains = jobStepGrainAndRequests.ToDictionary(_ => _.Key, _ => _.Value.Grain);
        var prepareAllJobStepsResult = await TryPrepareAllJobSteps(jobStepGrainAndRequests);

        if (PreparationWasIncomplete(prepareAllJobStepsResult))
        {
#pragma warning disable CA2201
            _ = await WriteStatusChanged(JobStatus.Failed, new("Failed while preparing job steps. Could not prepare all steps."));
#pragma warning restore CA2201
            return StartJobError.CouldNotPrepareJobSteps;
        }
        if (!await TryWriteStatusChanged(JobStatus.StartingSteps))
        {
            DeactivateOnIdleDuringShutdown();
            return StartJobError.Unknown;
        }

        // For a job with stages only the first one starts here - the rest follow as each stage completes.
        await OnBeforeStartingJobSteps();
        await RunDispatchHook(initializationMayBeIncomplete: false);
        var startJobStepsResult = await StartFirstStage(grainId);

        if (startJobStepsResult.TryGetError(out var startJobStepsError))
        {
            if (startJobStepsError is not (StartJobError.AllJobStepsFailedStarting or StartJobError.FailedStartingSomeJobSteps))
            {
                return startJobStepsError;
            }

            _ = await HandleCompletionResult(await HandleCompletion());
            if (State.Status is JobStatus.StartingSteps && !await TryEnterRunning())
            {
                return StartJobError.Unknown;
            }
            return startJobStepsError;
        }

        return await TryEnterRunning() ? Result<StartJobError>.Success() : StartJobError.Unknown;
    }

    async Task<Result<bool, OneOf.Types.None>> TryPrepareAllJobSteps(ReadOnlyDictionary<JobStepId, JobStepGrainAndRequest> jobStepRequests)
    {
        foreach (var chunk in jobStepRequests.Chunk(MaxConcurrentJobStepStartups))
        {
            using var executionStamp = JobExecutionStamp.Carry(State.ExecutionId);
            var prepareResults = await Task.WhenAll(chunk.Select(async idAndGrainAndRequest =>
            {
                var stage = _jobStepStages.GetValueOrDefault(idAndGrainAndRequest.Key, JobStepStage.First);
                var prepareResult = await idAndGrainAndRequest.Value.Grain.Prepare(idAndGrainAndRequest.Value.Request, stage);
                return (idAndGrainAndRequest.Key, prepareResult);
            }));

            var allPreparedInChunk = true;
            foreach (var (id, prepareResult) in prepareResults)
            {
                if (!prepareResult.TryGetError(out var prepareJobStepError))
                {
                    continue;
                }
                _logger.FailedPreparingJobStep(id, prepareJobStepError);
                allPreparedInChunk = false;
            }

            if (!allPreparedInChunk)
            {
                return false;
            }
        }
        return true;
    }

    async Task<Result<StartJobError>> StartAndSubscribeToJobSteps(GrainId grainId, Dictionary<JobStepId, IJobStep> allJobStepGrains)
    {
        await EnsureDispatchHook();
        _hasDispatchedSteps = true;
        _hasLiveStepTracking = true;
        var jobStepGrains = SelectWindow(allJobStepGrains);
        var stepsLeftWaiting = allJobStepGrains.Count - jobStepGrains.Count;
        var totalJobSteps = jobStepGrains.Count;
        var failedJobStepIds = new List<JobStepId>();
        var notLaunched = new List<JobStepDispatchRecord>();
        foreach (var chunk in jobStepGrains.Chunk(MaxConcurrentJobStepStartups))
        {
            (JobStepId Id, Result<StartJobStepError> Result, Exception? Exception)[] startResults;
            using (JobExecutionGeneration.Carry(ExecutionGeneration()))
            {
                startResults = await Task.WhenAll(chunk.Select(idAndGrain => TryStartJobStep(idAndGrain.Key, idAndGrain.Value, grainId)));
            }

            foreach (var (id, startResult, exception) in startResults)
            {
                if (exception is not null)
                {
                    if (!DispatchIsJournaled && (exception is NoEligibleJobWorker || !WatchdogIsEnabled))
                    {
                        failedJobStepIds.Add(id);
                        _logger.FailedStartingJobStep(exception, id);
                        continue;
                    }

                    // The start may have reached the step despite the exception: it keeps its place, is not counted and
                    // the same attempt is sent again by the watchdog.
                    _logger.KeepingUncertainDispatch(exception, id);
                    _uncertainDispatches.Add(id);
                    await TrySubscribeJobStep(id, jobStepGrains[id]);
                    continue;
                }
                if (!startResult.TryGetError(out var startError))
                {
                    await SubscribeJobStep(jobStepGrains[id].AsReference<IJobObserver>());
                    continue;
                }
                if (startError is StartJobStepError.AlreadyStarted or StartJobStepError.Completed)
                {
                    _logger.JobStepWasAlreadyStarted(id, startError);
                    continue;
                }
                if (DispatchIsJournaled)
                {
                    if (await ReadNotLaunched(id) is { } record)
                    {
                        notLaunched.Add(record);
                    }
                    else
                    {
                        _uncertainDispatches.Add(id);
                        await TrySubscribeJobStep(id, jobStepGrains[id]);
                    }
                }
                else
                {
                    failedJobStepIds.Add(id);
                }
                _logger.FailedStartingJobStep(id, startError);
            }
        }
        if (notLaunched.Count > 0)
        {
            await RecordJobStepsAsFailed(notLaunched.ConvertAll(_ => _.StepId), jobStepGrains);
            foreach (var record in notLaunched)
            {
                _ = await ApplyJournaledOutcome(Storage.StepDispatch!, State.ExecutionId!.Value, record);
            }
        }
        if (failedJobStepIds.Count > 0)
        {
            await RecordJobStepsAsFailed(failedJobStepIds, jobStepGrains);
            CountFailedStarts(failedJobStepIds);
        }
        var failed = failedJobStepIds.Count + notLaunched.Count;
        return failed == 0 ? Result<StartJobError>.Success() : GetFailedStartError(failed, totalJobSteps, stepsLeftWaiting);
    }

    void CountFailedStarts(List<JobStepId> failedJobStepIds)
    {
        State.Progress.FailedSteps += failedJobStepIds.Count;
        foreach (var failedJobStepId in failedJobStepIds)
        {
            // The failed row the start leaves behind is this outcome; it is not counted again from storage.
            _acceptedOutcomes.Add((failedJobStepId, _attemptsToRun.GetValueOrDefault(failedJobStepId, 1)));
            CountStepOutcomeInStage(failedJobStepId, succeeded: false);
            if (EffectiveMaxActiveSteps is not null)
            {
                // A step that never started leaves its place in the window to the next one.
                LeaveWindow(failedJobStepId);
                RemoveTrackedStep(failedJobStepId);
            }
        }
    }

    async Task RecordJobStepsAsFailed(List<JobStepId> jobStepIds, Dictionary<JobStepId, IJobStep> jobStepGrains)
    {
        foreach (var chunk in jobStepIds.Chunk(MaxConcurrentJobStepStartups))
        {
            await Task.WhenAll(chunk.Select(id => RecordJobStepStatus(id, jobStepGrains[id], JobStepStatus.Failed)));
        }
    }

    async Task RecordJobStepStatus(JobStepId id, IJobStep jobStep, JobStepStatus status)
    {
        try
        {
            var reportResult = await jobStep.ReportStatusChange(status);
            if (reportResult.TryGetError(out var error))
            {
                _logger.FailedRecordingJobStepStatus(id, status, error);
            }
        }
        catch (Exception ex)
        {
            _logger.FailedRecordingJobStepStatus(ex, id, status);
        }
    }

    async Task<(JobStepId Id, Result<StartJobStepError> Result, Exception? Exception)> TryStartJobStep(JobStepId id, IJobStep jobStep, GrainId grainId)
    {
        try
        {
            var retry = _attemptsToRun.TryGetValue(id, out var attempt) ? attempt : (int?)null;
            return (id, await SendDispatch(id, jobStep, grainId, retry), null);
        }
        catch (Exception ex)
        {
            return (id, StartJobStepError.Unknown, ex);
        }
    }

    Task SubscribeJobStep(IJobObserver observer)
    {
        _observers?.Subscribe(observer.GetPrimaryKey(), observer);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Answers a stop that the removal already counted, finishing what the first report of it left undone.
    /// </summary>
    /// <param name="stepId">The <see cref="JobStepId"/> of the step.</param>
    /// <returns>The result of saving the count and finishing the removal.</returns>
    /// <remarks>
    /// A removing step reports its stop until the job acknowledges it, and only then deletes itself. A report that
    /// arrives again was counted before, but saving the count or finalizing the removal may have failed, and the step
    /// is the one left to retry it. So the job saves what it counted and finishes the removal once every step is
    /// accounted for; a removal that is finished already has nothing left to do. The step's own hook ran when the stop
    /// was counted and does not run again.
    /// </remarks>
    async Task<Result<JobError>> FinishRemovalForCountedStop(JobStepId stepId)
    {
        try
        {
            return await HandleCompletionResult(await HandleCompletion());
        }
        catch (Exception ex)
        {
            _logger.Failed(ex);
            return JobError.UnknownError;
        }
        finally
        {
            // A counted step has nothing left to report, so it no longer holds the removal up as one still tracked.
            await ForgetCountedStep(stepId);
        }
    }

    async Task ForgetCountedStep(JobStepId stepId)
    {
        RemoveTrackedStep(stepId);
        LeaveWindow(stepId);
        await UnsubscribeJobStep(stepId);
    }

    Task UnsubscribeJobStep(JobStepId stepId)
    {
        _observers?.Unsubscribe(stepId);
        ForgetStepNotification(stepId);
        return Task.CompletedTask;
    }

    async Task<Result<JobError>> AcceptStepFailure(JobStepId stepId, int attempt, JobStepResult jobStepResult)
    {
        _acceptedOutcomes.Add((stepId, attempt));
        if (DecidesToRetry(stepId, jobStepResult, attempt))
        {
            // The failed attempt is persisted by the step; the job runs the next one after its backoff and counts
            // nothing yet.
            ScheduleStepRetry(stepId, attempt);
            return Result.Success<JobError>();
        }

        _logger.StepFailed(stepId);
        UncountStopDuringRemoval(stepId);
        var countedIdAdded = OutcomeCounted(stepId);
        _attemptsToRun.Remove(stepId);
        State.Progress.FailedSteps++;
        CountStepOutcomeInStage(stepId, succeeded: false);
        return await PerformStepEventHandling(stepId, jobStepResult, countedIdAdded: countedIdAdded);
    }
}
