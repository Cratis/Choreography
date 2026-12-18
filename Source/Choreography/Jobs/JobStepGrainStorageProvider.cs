// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Diagnostics;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using OneOf.Types;
using Orleans.Storage;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Represents an implementation of <see cref="IGrainStorage"/> for handling job state storage.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="JobStepGrainStorageProvider"/> class.
/// </remarks>
/// <param name="jobsStorage"><see cref="IJobsStorage"/> for resolving underlying storage.</param>
/// <param name="writeTimeout">The deadline for one state write, retries included. Reads are not bounded.</param>
public class JobStepGrainStorageProvider(IJobsStorage jobsStorage, TimeSpan writeTimeout) : IGrainStorage
{
    /// <summary>
    /// The default deadline for one state write.
    /// </summary>
    public static readonly TimeSpan DefaultWriteTimeout = TimeSpan.FromSeconds(30);

    static readonly JobStepStatus[] _statusPrecedence =
    [
        JobStepStatus.Removing,
        JobStepStatus.Failed,
        JobStepStatus.CompletedWithFailure,
        JobStepStatus.CompletedSuccessfully,
        JobStepStatus.Stopped,
        JobStepStatus.Running,
        JobStepStatus.Scheduled
    ];

    readonly ConcurrentDictionary<(JobStepKey Key, JobStepId Step), Task> _inFlight = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="JobStepGrainStorageProvider"/> class with the default write deadline.
    /// </summary>
    /// <param name="jobsStorage"><see cref="IJobsStorage"/> for resolving underlying storage.</param>
    public JobStepGrainStorageProvider(IJobsStorage jobsStorage)
        : this(jobsStorage, DefaultWriteTimeout)
    {
    }

    /// <inheritdoc/>
    public Task ClearStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
    {
        ThrowIfInvalidJobStateType(typeof(T), nameof(ClearStateAsync));
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public async Task ReadStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
    {
        var type = typeof(T);

        const string methodName = nameof(WriteStateAsync);
        ThrowIfInvalidJobStateType(type, methodName);

        if (grainId.TryGetGuidKey(out var jobStepId, out var keyExtension))
        {
            var key = (JobStepKey)keyExtension!;
            var jobStepStorage = (await jobsStorage.ResolveAsync(key.Scope, key.Namespace)).JobSteps;

            var readStateResult = await jobStepStorage.Read<T>(key.JobId, jobStepId);

            await readStateResult.Match(
                result => HandleSuccessfulRead(result, grainState),
                _ => Task.CompletedTask,
                error => Task.FromException(new JobStepGrainStorageProviderError(type, error, nameof(ReadStateAsync))));
        }
    }

    /// <inheritdoc/>
    public async Task WriteStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
    {
        var type = typeof(T);
        const string methodName = nameof(WriteStateAsync);

        ThrowIfInvalidJobStateType(type, methodName);

        if (!grainId.TryGetGuidKey(out var jobStepId, out var keyExtension))
        {
            return;
        }

        var key = (JobStepKey)keyExtension!;
        var jobStepStorage = (await jobsStorage.ResolveAsync(key.Scope, key.Namespace)).JobSteps;

        var actualState = (grainState.State as JobStepState)!;
        if (actualState.StatusChanges.SkipLast(1).Any(change => change.Status == JobStepStatus.Removing))
        {
            return;
        }
        switch (GetStatus(actualState))
        {
            case JobStepStatus.CompletedWithFailure:
            case JobStepStatus.Failed:
                await Bounded((key, jobStepId), () => HandleCatchNone(jobStepStorage.MoveToFailed(key.JobId, jobStepId, grainState.State), type, methodName), type, methodName);
                break;

            case JobStepStatus.CompletedSuccessfully:
                // The marker is written first: once the row is gone, the marker is the only proof the step succeeded.
                // When it cannot be recorded the row stays and the write fails, so the step reports a failure instead.
                await Bounded((key, jobStepId), () => RecordSuccessAndRemove(key, jobStepId, actualState, type, methodName), type, methodName);
                break;

            case JobStepStatus.Removing:
                await Bounded((key, jobStepId), () => HandleCatch(jobStepStorage.Remove(key.JobId, jobStepId), type, methodName), type, methodName);
                break;
            default:
                await Bounded((key, jobStepId), () => HandleCatchNone(jobStepStorage.Save(key.JobId, jobStepId, grainState.State), type, methodName), type, methodName);
                break;
        }
    }

    static JobStepStatus GetStatus(JobStepState state)
    {
        var latest = state.StatusChanges.Count > 0 ? state.StatusChanges[^1].Status : JobStepStatus.Unknown;
        return _statusPrecedence.Contains(latest) ? latest : JobStepStatus.Unknown;
    }

    static void ThrowIfInvalidJobStateType(Type type, string operationName) => JobStepStateType
        .Verify(type)
        .Switch(_ => { }, error => throw new JobStepGrainStorageProviderError(type, error, operationName));

    static async Task HandleCatchNone(Task<Catch<None, Storage.Jobs.JobStepError>> getResult, Type type, string methodName)
    {
        var maybeError = await getResult;
        await maybeError.Match(
            none => Task.CompletedTask,
            error => Task.FromException(new JobStepGrainStorageProviderError(type, error, methodName)),
            exception => Task.FromException(new JobStepGrainStorageProviderError(type, exception, methodName)));
    }

    static async Task HandleCatch(Task<Catch> getResult, Type type, string methodName)
    {
        var maybeError = await getResult;
        await maybeError.Match(none => Task.CompletedTask, error => Task.FromException(new JobStepGrainStorageProviderError(type, error, methodName)));
    }

    static Task HandleSuccessfulRead<T>(T state, IGrainState<T> grainState)
    {
        grainState.State = state;
        return Task.CompletedTask;
    }

    async Task RecordSuccessAndRemove(JobStepKey key, JobStepId jobStepId, JobStepState state, Type type, string methodName)
    {
        var storage = await jobsStorage.ResolveAsync(key.Scope, key.Namespace);
        if (storage.StepEvidence is { } evidence && state.ExecutionStamp is { } stamp)
        {
            await HandleCatch(evidence.RecordSuccess(key.JobId, stamp, jobStepId), type, methodName);
        }
        await HandleCatch(storage.JobSteps.Remove(key.JobId, jobStepId), type, methodName);
    }

    async Task Bounded((JobStepKey Key, JobStepId Step) step, Func<Task> startWrite, Type type, string methodName)
    {
        // The storage write takes no cancellation token, so a write that never settles is abandoned rather than
        // awaited, which releases the step gate the caller holds. An abandoned write may still land later, so the
        // next write for the same step waits for it first (within the same deadline); otherwise the stale write
        // could overwrite newer state or resurrect a removed or failed step.
        var clock = Stopwatch.StartNew();
        try
        {
            if (_inFlight.TryGetValue(step, out var previous))
            {
                await previous.WaitAsync(writeTimeout);
            }
        }
        catch (TimeoutException ex)
        {
            throw new JobStepGrainStorageProviderError(type, ex, methodName);
        }
        catch
        {
            // The previous write settled with its own error; it can no longer land, so go on.
        }

        var write = startWrite();
        _inFlight[step] = write;
        _ = write.ContinueWith(
            settled => _inFlight.TryRemove(new KeyValuePair<(JobStepKey, JobStepId), Task>(step, settled)),
            TaskScheduler.Default);

        try
        {
            await write.WaitAsync(writeTimeout - clock.Elapsed > TimeSpan.Zero ? writeTimeout - clock.Elapsed : TimeSpan.Zero);
        }
        catch (TimeoutException ex)
        {
            throw new JobStepGrainStorageProviderError(type, ex, methodName);
        }
    }
}
