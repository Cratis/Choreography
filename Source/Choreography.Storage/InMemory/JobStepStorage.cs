// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using OneOf.Types;

namespace Cratis.Choreography.Storage.InMemory;

/// <summary>
/// Represents an in-memory implementation of <see cref="IJobStepStorage"/>.
/// </summary>
public sealed class JobStepStorage : IJobStepStorage
{
    readonly ConcurrentDictionary<JobStepIdentifier, JobStepState> _steps = new();
    readonly ConcurrentDictionary<JobStepIdentifier, JobStepState> _failedSteps = new();
    readonly Lock _stepTransitions = new();

    /// <inheritdoc/>
    public Task<Catch> RemoveAllForJob(JobId jobId) => Attempt(() =>
    {
        RemoveAll(_steps, jobId);
        RemoveAll(_failedSteps, jobId);
    });

    /// <inheritdoc/>
    public Task<Catch> RemoveAllForJob(JobId jobId, Guid executionId) => Attempt(() =>
    {
        RemoveStamped(_steps, jobId, executionId);
        RemoveStamped(_failedSteps, jobId, executionId);
    });

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyCollection<JobId>>> GetJobIdsWithSteps() =>
        Task.FromResult<Catch<IReadOnlyCollection<JobId>>>(Catch.Success<IReadOnlyCollection<JobId>>(
            _steps.Keys.Concat(_failedSteps.Keys).Select(key => key.JobId).Distinct().ToArray()));

    /// <inheritdoc/>
    public Task<Catch> RemoveAllNonFailedForJob(JobId jobId) => Attempt(() => RemoveAll(_steps, jobId));

    /// <inheritdoc/>
    public Task<Catch> Remove(JobId jobId, JobStepId jobStepId) => Attempt(() =>
    {
        var key = new JobStepIdentifier(jobId, jobStepId);
        _steps.TryRemove(key, out _);
        _failedSteps.TryRemove(key, out _);
    });

    /// <inheritdoc/>
    public Task<Catch<IImmutableList<JobStepState>>> GetForJob(JobId jobId, params JobStepStatus[] statuses) =>
        ReadSteps(jobId, null, statuses);

    /// <inheritdoc/>
    public Task<Catch<IImmutableList<JobStepState>>> GetForExecution(JobId jobId, Guid executionId, params JobStepStatus[] statuses) =>
        ReadSteps(jobId, executionId, statuses);

    /// <inheritdoc/>
    public Task<Catch<int>> CountForJob(JobId jobId, params JobStepStatus[] statuses) => CountSteps(jobId, null, statuses);

    /// <inheritdoc/>
    public Task<Catch<int>> CountForExecution(JobId jobId, Guid executionId) => CountSteps(jobId, executionId, []);

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountByStatus(JobId jobId)
    {
        try
        {
            IReadOnlyDictionary<JobStepStatus, int> counts = ForJob(_steps, jobId, [])
                .Concat(ForJob(_failedSteps, jobId, []))
                .GroupBy(_ => _.Status)
                .ToDictionary(_ => _.Key, _ => _.Count());
            return Task.FromResult(Catch<IReadOnlyDictionary<JobStepStatus, int>>.Success(counts));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<IReadOnlyDictionary<JobStepStatus, int>>>(ex);
        }
    }

    /// <inheritdoc/>
    public Catch<IObservable<IEnumerable<JobStepState>>> ObserveForJob(JobId jobId)
    {
        try
        {
            throw new NotImplementedException();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public Task<Catch<TJobStepState, JobStepError>> Read<TJobStepState>(JobId jobId, JobStepId jobStepId)
    {
        try
        {
            if (JobStepStateType.Verify(typeof(TJobStepState)).TryGetError(out var error))
            {
                return Task.FromResult<Catch<TJobStepState, JobStepError>>(error);
            }

            var key = new JobStepIdentifier(jobId, jobStepId);
            if (_steps.TryGetValue(key, out var step) && step is TJobStepState)
            {
                return Task.FromResult<Catch<TJobStepState, JobStepError>>((TJobStepState)(object)step.CopyForStorage());
            }

            if (_failedSteps.TryGetValue(key, out var failedStep) && failedStep is TJobStepState)
            {
                return Task.FromResult<Catch<TJobStepState, JobStepError>>((TJobStepState)(object)failedStep.CopyForStorage());
            }

            return Task.FromResult<Catch<TJobStepState, JobStepError>>(JobStepError.NotFound);
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<TJobStepState, JobStepError>>(ex);
        }
    }

    /// <inheritdoc/>
    public Task<Catch<None, JobStepError>> Save<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState state)
    {
        try
        {
            if (JobStepStateType.Verify(typeof(TJobStepState)).TryGetError(out var error))
            {
                return Task.FromResult<Catch<None, JobStepError>>(error);
            }

            var key = new JobStepIdentifier(jobId, jobStepId);
            var actualState = (state as JobStepState)!.CopyForStorage();
            lock (_stepTransitions)
            {
                if (ShouldBeStoredInFailedCollection(actualState.Status))
                {
                    _failedSteps[key] = actualState;
                }
                else
                {
                    _steps[key] = actualState;

                    // A step that runs again after it failed leaves the failed collection.
                    _failedSteps.TryRemove(key, out _);
                }
            }

            return Task.FromResult<Catch<None, JobStepError>>(default(None));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<None, JobStepError>>(ex);
        }
    }

    /// <inheritdoc/>
    public Task<Catch<None, JobStepError>> MoveToFailed<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState jobStepState)
    {
        try
        {
            if (JobStepStateType.Verify(typeof(TJobStepState)).TryGetError(out var error))
            {
                return Task.FromResult<Catch<None, JobStepError>>(error);
            }

            var key = new JobStepIdentifier(jobId, jobStepId);
            lock (_stepTransitions)
            {
                _failedSteps[key] = (jobStepState as JobStepState)!.CopyForStorage();
                _steps.TryRemove(key, out _);
            }
            return Task.FromResult<Catch<None, JobStepError>>(default(None));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<None, JobStepError>>(ex);
        }
    }

    static bool ShouldBeStoredInFailedCollection(JobStepStatus status) => status is JobStepStatus.Failed or JobStepStatus.CompletedWithFailure;

    static Task<Catch> Attempt(Action action)
    {
        try
        {
            action();
            return Task.FromResult(Catch.Success());
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch>(ex);
        }
    }

    static void RemoveStamped(ConcurrentDictionary<JobStepIdentifier, JobStepState> collection, JobId jobId, Guid executionId)
    {
        foreach (var entry in collection)
        {
            if (entry.Key.JobId == jobId && entry.Value.ExecutionStamp == executionId)
            {
                collection.TryRemove(entry);
            }
        }
    }

    static void RemoveAll(ConcurrentDictionary<JobStepIdentifier, JobStepState> collection, JobId jobId)
    {
        foreach (var key in collection.Keys.Where(_ => _.JobId == jobId).ToArray())
        {
            collection.TryRemove(key, out _);
        }
    }

    static IEnumerable<JobStepState> ForJob(
        ConcurrentDictionary<JobStepIdentifier, JobStepState> collection,
        JobId jobId,
        JobStepStatus[] statuses,
        Guid? executionId = null)
    {
        var steps = collection.Where(_ => _.Key.JobId == jobId).Select(_ => _.Value);
        if (executionId is { } id)
        {
            steps = steps.Where(step => step.ExecutionStamp is null || step.ExecutionStamp == id);
        }

        return statuses.Length == 0 ? steps : steps.Where(_ => statuses.Contains(_.Status));
    }

    Task<Catch<IImmutableList<JobStepState>>> ReadSteps(JobId jobId, Guid? executionId, JobStepStatus[] statuses)
    {
        try
        {
            // A transition must not move a step from one collection to the other while both are being read.
            lock (_stepTransitions)
            {
                var steps = ForJob(_steps, jobId, statuses, executionId)
                    .Concat(ForJob(_failedSteps, jobId, statuses, executionId))
                    .Select(step => step.CopyForStorage())
                    .ToImmutableList();
                return Task.FromResult<Catch<IImmutableList<JobStepState>>>(steps);
            }
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<IImmutableList<JobStepState>>>(ex);
        }
    }

    Task<Catch<int>> CountSteps(JobId jobId, Guid? executionId, JobStepStatus[] statuses)
    {
        try
        {
            var count = ForJob(_steps, jobId, statuses, executionId).Count() + ForJob(_failedSteps, jobId, statuses, executionId).Count();
            return Task.FromResult<Catch<int>>(count);
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<int>>(ex);
        }
    }
}
