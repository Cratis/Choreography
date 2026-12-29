// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Reactive.Subjects;
using Cratis.Choreography.Jobs;
using Cratis.Monads;
using OneOf.Types;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// Defines a system that can store job state.
/// </summary>
public interface IJobStorage
{
    /// <summary>
    /// Get a specific job.
    /// </summary>
    /// <param name="jobId">The unique <see cref="JobId"/> for the job to get.</param>
    /// <returns>The job instance.</returns>
    Task<Catch<JobState, JobError>> GetJob(JobId jobId);

    /// <summary>
    /// Asks whether a job is certainly gone, for a caller that gives up on the job when it is.
    /// </summary>
    /// <param name="jobId">The unique <see cref="JobId"/> of the job.</param>
    /// <returns>True when storage has no such job, false when it has one, or a storage exception when it cannot tell.</returns>
    /// <remarks>
    /// Providers whose reads can miss a stored job, for example from a replica that lags behind, should override this
    /// with a read that cannot. The compatibility fallback trusts what <see cref="GetJob(JobId)"/> answers.
    /// </remarks>
    async Task<Catch<bool>> IsGone(JobId jobId) => (await GetJob(jobId)).Match<Catch<bool>>(
        _ => false,
        error => error is JobError.NotFound,
        exception => exception);

    /// <summary>
    /// Gets the stored type without reading the job's request.
    /// </summary>
    /// <param name="jobId">The job identity.</param>
    /// <returns>The stored type, not found, or a storage exception.</returns>
    /// <remarks>
    /// Providers should override this with a metadata-only read. The compatibility fallback reads the
    /// full job, so it cannot identify an unknown type whose request cannot be deserialized.
    /// </remarks>
    async Task<Catch<JobType, JobError>> GetJobType(JobId jobId) => (await GetJob(jobId)).Match<Catch<JobType, JobError>>(
        job => job.Type,
        error => error,
        exception => exception);

    /// <summary>
    /// Get all jobs of a given type with a given status.
    /// </summary>
    /// <param name="statuses">Optional params of <see cref="JobStatus"/> to filter on.</param>
    /// <returns>A collection of job state objects.</returns>
    /// <remarks>
    /// If no job statuses are specified, all jobs will be returned.
    /// </remarks>
    Task<Catch<IImmutableList<JobState>>> GetJobs(params JobStatus[] statuses);

    /// <summary>
    /// Get all jobs with the given statuses, leaving out stopped jobs whose stop has been finalized.
    /// </summary>
    /// <param name="statuses">Optional params of <see cref="JobStatus"/> to filter on.</param>
    /// <returns>A collection of job state objects.</returns>
    /// <remarks>
    /// Only jobs that are <see cref="JobStatus.Stopped"/> with <see cref="JobState.StopFinalized"/> set are left out;
    /// a <see cref="JobStatus.Removing"/> job is kept. The compatibility fallback filters what
    /// <see cref="GetJobs(JobStatus[])"/> returns, so it costs the same as reading every stopped job. Providers should
    /// override this to filter in storage, before the jobs are deserialized.
    /// </remarks>
    async Task<Catch<IImmutableList<JobState>>> GetJobsExcludingFinalizedStops(params JobStatus[] statuses) =>
        (await GetJobs(statuses)).Match<Catch<IImmutableList<JobState>>>(
            jobs => jobs.Where(job => !(job.Status is JobStatus.Stopped && job.StopFinalized)).ToImmutableList(),
            exception => exception);

    /// <summary>
    /// Gets one bounded page of jobs selected by storage-side filters.
    /// </summary>
    /// <param name="query">The type, status, age, and page selection.</param>
    /// <returns>A page of job state objects, ordered by creation time and identity.</returns>
    Task<Catch<IImmutableList<JobState>>> GetJobs(JobQuery query);

    /// <summary>
    /// Observe jobs of a given type with a given status.
    /// </summary>
    /// <param name="statuses">Optional params of <see cref="JobStatus"/> to filter on.</param>
    /// <returns>An observable of collection of job state objects.</returns>
    /// <remarks>
    /// If no job statuses are specified, all jobs will be observed.
    /// </remarks>
    Catch<ISubject<IEnumerable<JobState>>> ObserveJobs(params JobStatus[] statuses);

    /// <summary>
    /// Remove a job.
    /// </summary>
    /// <param name="jobId">The <see cref="JobId"/> of the job to remove.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> Remove(JobId jobId);

    /// <summary>
    /// Removes a job only when it is in an immutable terminal state.
    /// </summary>
    /// <param name="jobId">The <see cref="JobId"/> of the job to remove.</param>
    /// <returns>Whether a terminal job was removed.</returns>
    /// <remarks>
    /// This conditional operation is intentionally separate from normal job removal so retention can never
    /// delete a preparing, running, stopped, or removing job.
    /// </remarks>
    Task<Catch<bool>> RemoveTerminal(JobId jobId);

    /// <summary>
    /// Conditionally removes the selected terminal execution if it is older than the cutoff.
    /// </summary>
    /// <param name="jobId">The job to remove.</param>
    /// <param name="expectedExecutionId">The selected job's execution ID, or null for a pre-upgrade job.</param>
    /// <param name="createdBefore">An exclusive cutoff, or null to omit the cutoff.</param>
    /// <returns>True if a row was removed, false if no row matched, or an exception if removal failed or is unsupported.</returns>
    /// <remarks>
    /// The default reports <see cref="NotSupportedException"/> without deleting anything. Custom providers must
    /// override this member to enable automatic clear and retention. In one conditional delete, match the job ID,
    /// terminal status, execution ID (null matches only an unstamped row), and the cutoff when supplied. Do not
    /// delegate to an overload that omits any of these checks.
    /// </remarks>
    Task<Catch<bool>> RemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore) =>
        Task.FromResult<Catch<bool>>(new NotSupportedException());

    /// <summary>
    /// Conditionally removes the selected terminal execution if its age and status history still match.
    /// </summary>
    /// <param name="jobId">The job to remove.</param>
    /// <param name="expectedExecutionId">The selected job's execution ID, or null for a pre-upgrade job.</param>
    /// <param name="createdBefore">An exclusive creation cutoff, or null to omit the cutoff.</param>
    /// <param name="expectedStatusChanges">The observed number of status changes in the selected execution.
    /// A negative count never matches and can be used to check support without deleting anything.</param>
    /// <returns>Whether the execution was removed, or an exception if the operation failed or is unsupported.</returns>
    Task<Catch<bool>> RemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore, int expectedStatusChanges) =>
        Task.FromResult<Catch<bool>>(new NotSupportedException());

    /// <summary>
    /// Replaces an existing failed execution. Never inserts a job.
    /// </summary>
    /// <param name="jobId">The job to reopen.</param>
    /// <param name="expectedExecutionId">The failed execution's ID. Null matches only a pre-upgrade job with no ID.</param>
    /// <param name="reopened">The replacement execution's state.</param>
    /// <typeparam name="TJobState">The type of state to store.</typeparam>
    /// <returns>Whether the failed execution was replaced, or an exception if the write failed or is unsupported.</returns>
    Task<Catch<bool>> TryReopenFailed<TJobState>(JobId jobId, Guid? expectedExecutionId, TJobState reopened) =>
        Task.FromResult<Catch<bool>>(new NotSupportedException());

    /// <summary>
    /// Replaces an existing terminal execution of the given status with a state that runs again, in one conditional write,
    /// so retention removing the terminal job and the retry reopening it cannot both win. Never inserts a job.
    /// </summary>
    /// <param name="jobId">The job to reopen.</param>
    /// <param name="expectedExecutionId">The terminal execution's ID. Null matches only a pre-upgrade job with no ID.</param>
    /// <param name="expectedStatus">The terminal status the stored job has to be in.</param>
    /// <param name="reopened">The replacement state.</param>
    /// <typeparam name="TJobState">The type of state to store.</typeparam>
    /// <returns>Whether the execution was replaced, or an exception if the write failed or is unsupported.</returns>
    Task<Catch<bool>> TryReopen<TJobState>(JobId jobId, Guid? expectedExecutionId, JobStatus expectedStatus, TJobState reopened) =>
        Task.FromResult<Catch<bool>>(new NotSupportedException());

    /// <summary>
    /// Read the state of a job.
    /// </summary>
    /// <param name="jobId">The <see cref="JobId"/> of the job to read.</param>
    /// <returns>Job state instance or null if it doesn't exist.</returns>
    /// <typeparam name="TJobState">Type of <see cref="JobState"/> to return.</typeparam>
    Task<Catch<TJobState, JobError>> Read<TJobState>(JobId jobId);

    /// <summary>
    /// Save the state of a job.
    /// </summary>
    /// <param name="jobId">The <see cref="JobId"/> of the job to save.</param>
    /// <param name="state"><see cref="JobState"/> to save.</param>
    /// <typeparam name="TJobState">Type of <see cref="JobState"/> to save.</typeparam>
    /// <returns>Awaitable task.</returns>
    Task<Catch<None, JobError>> Save<TJobState>(JobId jobId, TJobState state);

    /// <summary>
    /// Get all jobs of a given type with a given status.
    /// </summary>
    /// <typeparam name="TJobType">Type of job to get for.</typeparam>
    /// <param name="statuses">Optional params of <see cref="JobStatus"/> to filter on.</param>
    /// <returns>A collection of job state objects.</returns>
    /// <typeparam name="TJobState">Type of <see cref="JobState"/> to return.</typeparam>
    /// <remarks>
    /// If no job statuses are specified, all jobs of the given type will be returned.
    /// </remarks>
    Task<Catch<IImmutableList<TJobState>, JobError>> GetJobs<TJobType, TJobState>(params JobStatus[] statuses);

    /// <summary>
    /// Gets a keyset page of job metadata, including job types that are not registered locally.
    /// </summary>
    /// <param name="query">The type, status, age, and cursor selection. Skip is ignored.</param>
    /// <returns>A page ordered by creation time and identity, without job requests.</returns>
    Task<Catch<IImmutableList<JobSummary>>> GetJobSummaries(JobQuery query) =>
        Task.FromResult<Catch<IImmutableList<JobSummary>>>(new NotSupportedException());

    /// <summary>
    /// Fails an existing job and appends a status change if its execution, status, and history still match the expected values.
    /// </summary>
    /// <param name="jobId">The job identity.</param>
    /// <param name="expectedExecutionId">The observed execution ID. Null matches only a legacy job with no ID.</param>
    /// <param name="expectedStatuses">The statuses the job may still have.</param>
    /// <param name="expectedStatusChanges">The expected number of stored status changes.</param>
    /// <param name="change">The failure status change to append.</param>
    /// <returns>Whether the update was applied. A missing job or changed execution, status, or history count returns false.</returns>
    Task<Catch<bool>> TryFailJob(JobId jobId, Guid? expectedExecutionId, JobStatus[] expectedStatuses, int expectedStatusChanges, JobStatusChanged change) =>
        Task.FromResult<Catch<bool>>(new NotSupportedException());

    /// <summary>
    /// Persists one counted outcome and the corresponding progress together.
    /// </summary>
    /// <param name="jobId">The job that counted the outcome.</param>
    /// <param name="stepId">The newly counted step, already included in <paramref name="state"/>.</param>
    /// <param name="state">Updated state, used for progress and for providers that require a full save.</param>
    /// <typeparam name="TJobState">The type of job state.</typeparam>
    /// <returns>Whether the outcome was saved.</returns>
    /// <remarks>
    /// An incremental implementation must treat counted IDs as a set and must not create a job. Providers without
    /// a partial update use a full save; this is also the fallback for SQL, which has no portable JSON patch.
    /// </remarks>
    async Task<Catch<bool>> RecordCountedOutcome<TJobState>(JobId jobId, JobStepId stepId, TJobState state)
        where TJobState : JobState
    {
        try
        {
            var saved = await Save(jobId, state);
            if (saved.TryGetException(out var saveException))
            {
                return saveException;
            }
            if (saved.TryGetError(out var error))
            {
                return new InvalidOperationException($"The counted outcome for job {jobId} was not saved: {error}.");
            }
            return true;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
