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
    readonly ConcurrentDictionary<JobStepIdentifier, StoredStep> _steps = new();
    readonly ConcurrentDictionary<JobStepIdentifier, StoredStep> _failedSteps = new();

    /// <inheritdoc/>
    public Task<Catch> RemoveAllForJob(JobId jobId) => Attempt(() =>
    {
        RemoveAll(_steps, jobId);
        RemoveAll(_failedSteps, jobId);
    });

    /// <inheritdoc/>
    public Task<Catch> RemoveAllForJob(JobId jobId, Guid executionId) => RemoveForStamp(jobId, executionId);

    /// <inheritdoc/>
    public Task<Catch> RemoveUnstampedForJob(JobId jobId) => RemoveForStamp(jobId, null);

    /// <inheritdoc/>
    public Task<Catch> RemoveUnstampedForJob(JobId jobId, IReadOnlyCollection<JobStepId> stepIds) => Attempt(() =>
    {
        foreach (var stepId in stepIds)
        {
            var key = new JobStepIdentifier(jobId, stepId);
            RemoveIfUnstamped(_steps, key);
            RemoveIfUnstamped(_failedSteps, key);
        }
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
    public Task<Catch<IImmutableList<JobStepState>>> GetForJob(JobId jobId, params JobStepStatus[] statuses)
    {
        try
        {
            var steps = ForJob(_steps, jobId, statuses)
                .Concat(ForJob(_failedSteps, jobId, statuses))
                .Select(step => step.CopyForStorage())
                .ToImmutableList();

            return Task.FromResult<Catch<IImmutableList<JobStepState>>>(steps);
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<IImmutableList<JobStepState>>>(ex);
        }
    }

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyCollection<JobStepId>>> GetUnstampedStepIds(JobId jobId) =>
        Task.FromResult(Catch.Success<IReadOnlyCollection<JobStepId>>([.. ForJob(_steps, jobId, [])
            .Concat(ForJob(_failedSteps, jobId, []))
            .Where(step => step.ExecutionStamp is null)
            .Select(step => step.Id.JobStepId)]));

    /// <inheritdoc/>
    public Task<Catch<int>> CountForJob(JobId jobId, params JobStepStatus[] statuses)
    {
        try
        {
            var count = ForJob(_steps, jobId, statuses).Count() + ForJob(_failedSteps, jobId, statuses).Count();
            return Task.FromResult<Catch<int>>(count);
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<int>>(ex);
        }
    }

    /// <inheritdoc/>
    public Task<Catch<int>> CountForRestart(JobId jobId, Guid? executionId)
    {
        try
        {
            var count = ForJob(_steps, jobId, []).Concat(ForJob(_failedSteps, jobId, []))
                .Count(step => executionId is null || step.ExecutionStamp is null || step.ExecutionStamp == executionId);
            return Task.FromResult<Catch<int>>(count);
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<int>>(ex);
        }
    }

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountByStatus(JobId jobId) => CountByStatusCore(jobId, null);

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountByStatus(JobId jobId, Guid? executionId) =>
        executionId is null ? CountByStatus(jobId) : CountByStatusCore(jobId, executionId);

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
            if (_steps.TryGetValue(key, out var step) && step.State is TJobStepState)
            {
                return Task.FromResult<Catch<TJobStepState, JobStepError>>((TJobStepState)(object)step.State.CopyForStorage());
            }

            if (_failedSteps.TryGetValue(key, out var failedStep) && failedStep.State is TJobStepState)
            {
                return Task.FromResult<Catch<TJobStepState, JobStepError>>((TJobStepState)(object)failedStep.State.CopyForStorage());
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
            if (ShouldBeStoredInFailedCollection(actualState.Status))
            {
                _failedSteps[key] = new(actualState);
            }
            else
            {
                _steps[key] = new(actualState);

                // A step that runs again after it failed leaves the failed collection.
                _failedSteps.TryRemove(key, out _);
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
            _failedSteps[key] = new((jobStepState as JobStepState)!.CopyForStorage());
            _steps.TryRemove(key, out _);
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

    static void RemoveForStamp(ConcurrentDictionary<JobStepIdentifier, StoredStep> collection, JobId jobId, Guid? executionId)
    {
        foreach (var entry in collection)
        {
            if (entry.Key.JobId == jobId && entry.Value.State.ExecutionStamp == executionId)
            {
                collection.TryRemove(entry);
            }
        }
    }

    static void RemoveIfUnstamped(ConcurrentDictionary<JobStepIdentifier, StoredStep> collection, JobStepIdentifier key)
    {
        if (collection.TryGetValue(key, out var entry) && entry.State.ExecutionStamp is null)
        {
            collection.TryRemove(KeyValuePair.Create(key, entry));
        }
    }

    static void RemoveAll(ConcurrentDictionary<JobStepIdentifier, StoredStep> collection, JobId jobId)
    {
        foreach (var key in collection.Keys.Where(_ => _.JobId == jobId).ToArray())
        {
            collection.TryRemove(key, out _);
        }
    }

    static IEnumerable<JobStepState> ForJob(ConcurrentDictionary<JobStepIdentifier, StoredStep> collection, JobId jobId, JobStepStatus[] statuses)
    {
        var steps = collection.Where(_ => _.Key.JobId == jobId).Select(_ => _.Value.State);
        return statuses.Length == 0 ? steps : steps.Where(_ => statuses.Contains(_.Status));
    }

    Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountByStatusCore(JobId jobId, Guid? executionId)
    {
        try
        {
            var steps = ForJob(_steps, jobId, []).Concat(ForJob(_failedSteps, jobId, []));
            if (executionId is { } stamp)
            {
                steps = steps.Where(step => step.ExecutionStamp is null || step.ExecutionStamp == stamp);
            }

            IReadOnlyDictionary<JobStepStatus, int> counts = steps
                .GroupBy(_ => _.Status)
                .ToDictionary(_ => _.Key, _ => _.Count());
            return Task.FromResult(Catch<IReadOnlyDictionary<JobStepStatus, int>>.Success(counts));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<IReadOnlyDictionary<JobStepStatus, int>>>(ex);
        }
    }

    Task<Catch> RemoveForStamp(JobId jobId, Guid? executionId) => Attempt(() =>
    {
        RemoveForStamp(_steps, jobId, executionId);
        RemoveForStamp(_failedSteps, jobId, executionId);
    });

    /// <summary>
    /// Compares stored entries by reference even if a derived <see cref="JobStepState"/> overrides equality.
    /// </summary>
    /// <param name="state">The stored step state.</param>
    sealed class StoredStep(JobStepState state)
    {
        public JobStepState State { get; } = state;
    }
}
