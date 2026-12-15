// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Jobs;
using Cratis.Monads;
using OneOf.Types;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// Defines the storage for a <see cref="JobStepState"/>.
/// </summary>
public interface IJobStepStorage
{
    /// <summary>
    /// Remove the state for all job steps within a specific job.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> the step belongs to.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> RemoveAllForJob(JobId jobId);

    /// <summary>
    /// Removes only the stored steps of the specified job execution.
    /// </summary>
    /// <param name="jobId">The job the steps belong to.</param>
    /// <param name="executionId">The execution stamp to match. Unstamped steps are not eligible.</param>
    /// <returns>The result of removing the stamped steps. The default does not delete anything.</returns>
    Task<Catch> RemoveAllForJob(JobId jobId, Guid executionId) => Task.FromResult(Catch.Success());

    /// <summary>
    /// Finds the owners of stored steps that may need orphan cleanup.
    /// </summary>
    /// <returns>The job IDs with steps, or an empty collection when the provider does not support the sweep.</returns>
    Task<Catch<IReadOnlyCollection<JobId>>> GetJobIdsWithSteps() =>
        Task.FromResult<Catch<IReadOnlyCollection<JobId>>>(Catch.Success<IReadOnlyCollection<JobId>>([]));

    /// <summary>
    /// Remove the state for all non-failed job steps within a specific job.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> the step belongs to.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> RemoveAllNonFailedForJob(JobId jobId);

    /// <summary>
    /// Remove the state for a specific job step.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> the step belongs to.</param>
    /// <param name="jobStepId"><see cref="JobStepId"/> for the step.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> Remove(JobId jobId, JobStepId jobStepId);

    /// <summary>
    /// Get all job steps for a specific job.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> to get for.</param>
    /// <param name="statuses">Optional collection of <see cref="JobStepStatus"/> to get for. If not specified, all will be returned.</param>
    /// <returns>A collection of job step state objects.</returns>
    Task<Catch<IImmutableList<JobStepState>>> GetForJob(JobId jobId, params JobStepStatus[] statuses);

    /// <summary>
    /// Gets the steps of an execution, including unstamped steps that might belong to it.
    /// </summary>
    /// <param name="jobId">The job the steps belong to.</param>
    /// <param name="executionId">The execution stamp to match.</param>
    /// <param name="statuses">The statuses to match, or none to include all statuses.</param>
    /// <returns>The matching step states.</returns>
    async Task<Catch<IImmutableList<JobStepState>>> GetForExecution(JobId jobId, Guid executionId, params JobStepStatus[] statuses)
    {
        var steps = await GetForJob(jobId, statuses).ConfigureAwait(false);
        return steps.TryGetException(out var exception)
            ? exception
            : steps.AsT0.Where(step => step.ExecutionStamp is null || step.ExecutionStamp == executionId).ToImmutableList();
    }

    /// <summary>
    /// Count the number of job steps for a specific job for a specific status.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> to count for.</param>
    /// <param name="statuses">Optional collection of <see cref="JobStepStatus"/> to count for. If not specified, all will be counted.</param>
    /// <returns>The number of job steps for the job that holds the specified status.</returns>
    Task<Catch<int>> CountForJob(JobId jobId, params JobStepStatus[] statuses);

    /// <summary>
    /// Counts steps of an execution, including unstamped steps that might belong to it.
    /// </summary>
    /// <param name="jobId">The job the steps belong to.</param>
    /// <param name="executionId">The execution stamp to match.</param>
    /// <returns>The number of matching steps.</returns>
    async Task<Catch<int>> CountForExecution(JobId jobId, Guid executionId)
    {
        var steps = await GetForExecution(jobId, executionId).ConfigureAwait(false);
        return steps.TryGetException(out var exception) ? exception : steps.AsT0.Count;
    }

    /// <summary>
    /// Count the job steps of a specific job grouped by their status.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> to count for.</param>
    /// <returns>The number of job steps per <see cref="JobStepStatus"/>; a status without steps is absent.</returns>
    /// <remarks>
    /// A successfully completed step is normally removed from storage, so storage holds the steps that are not done
    /// or did not succeed. The default implementation reads the steps and groups them; a storage should override it
    /// with a query that does not materialize the steps.
    /// </remarks>
    async Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountByStatus(JobId jobId)
    {
        var steps = await GetForJob(jobId).ConfigureAwait(false);
        if (steps.TryGetException(out var exception))
        {
            return exception;
        }

        IReadOnlyDictionary<JobStepStatus, int> counts = steps.AsT0
            .GroupBy(_ => _.Status)
            .ToDictionary(_ => _.Key, _ => _.Count());
        return Catch<IReadOnlyDictionary<JobStepStatus, int>>.Success(counts);
    }

    /// <summary>
    /// Observe job steps for a specific job.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> to observe for.</param>
    /// <returns>An observable of collection of job step state objects.</returns>
    Catch<IObservable<IEnumerable<JobStepState>>> ObserveForJob(JobId jobId);

    /// <summary>
    /// Read the state for a specific job step.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> the step belongs to.</param>
    /// <param name="jobStepId"><see cref="JobStepId"/> for the step.</param>
    /// <typeparam name="TJobStepState">Concrete type of <see cref="JobStepState"/> to read.</typeparam>
    /// <returns><see cref="JobStepState"/> if it was found, null if not.</returns>
    Task<Catch<TJobStepState, JobStepError>> Read<TJobStepState>(JobId jobId, JobStepId jobStepId);

    /// <summary>
    /// Save the state for a specific job step.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> the step belongs to.</param>
    /// <param name="jobStepId"><see cref="JobStepId"/> for the step.</param>
    /// <param name="state">The <see cref="JobStepState"/> to save.</param>
    /// <typeparam name="TJobStepState">Concrete type of <see cref="JobStepState"/> to save.</typeparam>
    /// <returns>Awaitable task.</returns>
    Task<Catch<None, JobStepError>> Save<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState state);

    /// <summary>
    /// Move a job step being failed.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> the step belongs to.</param>
    /// <param name="jobStepId"><see cref="JobStepId"/> for the step.</param>
    /// <param name="jobStepState">The <see cref="JobStepState"/> to move.</param>
    /// <typeparam name="TJobStepState">Concrete type of <see cref="JobStepState"/> to move.</typeparam>
    /// <returns>Awaitable task.</returns>
    Task<Catch<None, JobStepError>> MoveToFailed<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState jobStepState);
}
