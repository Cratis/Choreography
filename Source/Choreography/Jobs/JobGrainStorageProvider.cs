// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OneOf.Types;
using Orleans.Storage;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Represents an implementation of <see cref="IGrainStorage"/> for handling job state storage.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="JobGrainStorageProvider"/> class.
/// </remarks>
/// <param name="jobsStorage"><see cref="IJobsStorage"/> for resolving underlying storage.</param>
public partial class JobGrainStorageProvider(IJobsStorage jobsStorage) : IGrainStorage
{
    readonly ILogger<JobGrainStorageProvider> _logger = NullLogger<JobGrainStorageProvider>.Instance;

    /// <summary>
    /// Initializes a new instance of the <see cref="JobGrainStorageProvider"/> class with logging.
    /// </summary>
    /// <param name="jobsStorage">The jobs storage.</param>
    /// <param name="logger">The logger.</param>
    public JobGrainStorageProvider(IJobsStorage jobsStorage, ILogger<JobGrainStorageProvider> logger) : this(jobsStorage)
    {
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task ClearStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
    {
        var type = typeof(T);
        ThrowIfInvalidJobStateType(type, nameof(ClearStateAsync));

        if (grainId.TryGetGuidKey(out var jobId, out var keyExtension))
        {
            var key = (JobKey)keyExtension!;
            var storage = jobsStorage.GetFor(key.Scope, key.Namespace);
            var jobStorage = storage.Jobs;
            var jobStepStorage = storage.JobSteps;

            if (grainState.State is JobState { Status: JobStatus.CompletedSuccessfully or JobStatus.CompletedWithFailures } completed)
            {
                var executionId = completed.ExecutionId;

                // Capture legacy steps before the row delete releases the ID for reuse, but do not remove them yet.
                var unstampedSteps = await CaptureUnstampedSteps(_logger, jobStepStorage, jobId);
                await RemoveCompletedExecution(jobStorage, jobId, executionId, type);
                await RemoveUnstamped(_logger, jobStepStorage, jobId, unstampedSteps);
                if (executionId is { } stamp)
                {
                    await RemoveCompletedExecutionSteps(_logger, jobStepStorage, jobId, stamp);
                    await RemoveEvidence(_logger, storage, jobId, stamp);
                    await RemoveDispatchJournal(_logger, storage, jobId, stamp);
                }
            }
            else
            {
                await HandleCatch(jobStepStorage.RemoveAllForJob(jobId), type, nameof(ClearStateAsync));
                await RemoveEvidence(_logger, storage, jobId, null);
                await RemoveDispatchJournal(_logger, storage, jobId, null);
                await HandleCatch(jobStorage.Remove(jobId), type, nameof(ClearStateAsync));
            }

            // Only once the job is gone: until then a job document that still says it has a plan needs it.
            if (grainState.State is JobState { StoredStepPlanIncarnation: { } incarnation } && storage.StepPlans is { } stepPlans)
            {
                try
                {
                    await HandleCatch(stepPlans.RemoveForJob(jobId, incarnation), type, nameof(ClearStateAsync));
                }
                catch (Exception exception)
                {
                    FailedRemovingStoredStepPlan(_logger, exception);
                }
            }
        }
    }

    /// <inheritdoc/>
    public async Task ReadStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
    {
        var type = typeof(T);
        ThrowIfInvalidJobStateType(type, nameof(ReadStateAsync));

        if (grainId.TryGetGuidKey(out var jobId, out var keyExtension))
        {
            var key = (JobKey)keyExtension!;

            var jobStorage = jobsStorage.GetFor(key.Scope, key.Namespace).Jobs;
            var readStateResult = await jobStorage.Read<T>(jobId);
            await readStateResult.Match(
                state =>
                {
                    grainState.State = state;
                    return Task.CompletedTask;
                },
                _ => Task.CompletedTask,
                error => Task.FromException(new JobGrainStorageProviderError(type, error, nameof(ReadStateAsync))));
        }
    }

    /// <inheritdoc/>
    public async Task WriteStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
    {
        var type = typeof(T);
        ThrowIfInvalidJobStateType(type, nameof(WriteStateAsync));

        if (grainId.TryGetGuidKey(out var jobId, out var keyExtension))
        {
            var key = (JobKey)keyExtension!;
            var jobStorage = jobsStorage.GetFor(key.Scope, key.Namespace).Jobs;
            var state = (grainState.State as JobState)!;
            state.Id = jobId;
            await HandleCatchNone(jobStorage.Save(jobId, grainState.State), type, nameof(WriteStateAsync));
        }
    }

    /// <summary>
    /// Removes the dispatch records for a retired execution or job, logging any removal failure.
    /// </summary>
    /// <param name="logger">The logger for cleanup failures.</param>
    /// <param name="storage">The storage of the job's scope and namespace.</param>
    /// <param name="jobId">The job ID.</param>
    /// <param name="executionId">The execution ID, or null to remove all dispatch records for the job.</param>
    /// <returns>A task that completes after the removal attempt.</returns>
    internal static async Task RemoveDispatchJournal(ILogger logger, JobsStorage storage, JobId jobId, Guid? executionId)
    {
        if (storage.StepDispatch is not { } dispatch)
        {
            return;
        }
        try
        {
            var removed = await (executionId is { } execution ? dispatch.RemoveForExecution(jobId, execution) : dispatch.RemoveForJob(jobId));
            removed.RethrowError();
        }
        catch (Exception exception)
        {
            FailedRemovingStepDispatch(logger, exception);
        }
    }

    /// <summary>
    /// Captures legacy step IDs before a terminal job row is removed, skipping legacy cleanup if the read fails.
    /// </summary>
    /// <param name="logger">The logger for read failures.</param>
    /// <param name="storage">The step storage of the job's scope and namespace.</param>
    /// <param name="jobId">The job ID.</param>
    /// <returns>The observed unstamped step IDs.</returns>
    internal static async Task<IReadOnlyCollection<JobStepId>> CaptureUnstampedSteps(ILogger logger, IJobStepStorage storage, JobId jobId)
    {
        try
        {
            var steps = await storage.GetForJob(jobId);
            steps.RethrowError();
            return steps.AsT0.Where(step => step.ExecutionStamp is null).Select(step => step.Id.JobStepId).ToArray();
        }
        catch (Exception exception)
        {
            FailedReadingUnstampedSteps(logger, jobId, exception);
            return [];
        }
    }

    static async Task RemoveCompletedExecution(IJobStorage storage, JobId jobId, Guid? executionId, Type type)
    {
        var removed = await storage.RemoveTerminal(jobId, executionId, null);
        if (removed.TryGetException(out var error))
        {
            throw new JobGrainStorageProviderError(type, error, nameof(ClearStateAsync));
        }
        if (!removed.AsT0)
        {
            throw new JobGrainStorageProviderError(type, new InvalidOperationException("The terminal execution was not removed."), nameof(ClearStateAsync));
        }
    }

    static async Task RemoveUnstamped(ILogger<JobGrainStorageProvider> logger, IJobStepStorage storage, JobId jobId, IReadOnlyCollection<JobStepId> stepIds)
    {
        if (stepIds.Count == 0)
        {
            return;
        }

        try
        {
            (await UnstampedStepRemoval.Remove(logger, storage, jobId, stepIds)).RethrowError();
        }
        catch (Exception exception)
        {
            FailedRemovingUnstampedSteps(logger, jobId, exception);
        }
    }

    static async Task RemoveCompletedExecutionSteps(ILogger<JobGrainStorageProvider> logger, IJobStepStorage storage, JobId jobId, Guid executionId)
    {
        try
        {
            (await storage.RemoveAllForJob(jobId, executionId)).RethrowError();
        }
        catch (Exception exception)
        {
            // The row is already gone; cleanup failure cannot turn it back into an uncleared job.
            FailedRemovingCompletedExecutionSteps(logger, jobId, exception);
        }
    }

    static async Task RemoveEvidence(ILogger<JobGrainStorageProvider> logger, JobsStorage storage, JobId jobId, Guid? executionId)
    {
        if (storage.StepEvidence is not { } evidence)
        {
            return;
        }

        try
        {
            var removed = await (executionId is { } execution ? evidence.RemoveForExecution(jobId, execution) : evidence.RemoveForJob(jobId));
            if (removed.TryGetException(out var exception))
            {
                FailedRemovingStepEvidence(logger, exception);
            }
        }
        catch (Exception exception)
        {
            FailedRemovingStepEvidence(logger, exception);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Failed reading unstamped steps before removing terminal job {JobId}")]
    static partial void FailedReadingUnstampedSteps(ILogger logger, JobId jobId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Failed removing unstamped steps of the removed job {JobId}")]
    static partial void FailedRemovingUnstampedSteps(ILogger<JobGrainStorageProvider> logger, JobId jobId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Could not remove the steps of the removed job {JobId}; they are left for orphan cleanup")]
    static partial void FailedRemovingCompletedExecutionSteps(ILogger<JobGrainStorageProvider> logger, JobId jobId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Could not remove the step dispatch journal of the removed job")]
    static partial void FailedRemovingStepDispatch(ILogger logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Could not remove the step success evidence of the removed job; it stays until the job's execution is cleaned up")]
    static partial void FailedRemovingStepEvidence(ILogger<JobGrainStorageProvider> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Could not remove the stored step plan of the removed job; it is left for the cleanup of orphaned step plans")]
    static partial void FailedRemovingStoredStepPlan(ILogger<JobGrainStorageProvider> logger, Exception exception);

    static void ThrowIfInvalidJobStateType(Type type, string operationName) => JobStateType
        .Verify(type)
        .Switch(_ => { }, error => throw new JobGrainStorageProviderError(type, error, operationName));

    static async Task HandleCatchNone(Task<Catch<None, Storage.Jobs.JobError>> getResult, Type type, string methodName)
    {
        var monad = await getResult;
        await monad.Match(
            _ => Task.CompletedTask,
            error => Task.FromException(new JobGrainStorageProviderError(type, error, methodName)),
            error => Task.FromException(new JobGrainStorageProviderError(type, error, methodName)));
    }

    static async Task HandleCatch(Task<Catch> getResult, Type type, string methodName)
    {
        var monad = await getResult;
        await monad.Match(_ => Task.CompletedTask, error => Task.FromException(new JobGrainStorageProviderError(type, error, methodName)));
    }
}
