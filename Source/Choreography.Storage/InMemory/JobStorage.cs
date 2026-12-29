// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reactive.Subjects;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using OneOf.Types;

namespace Cratis.Choreography.Storage.InMemory;

/// <summary>
/// Represents an in-memory implementation of <see cref="IJobStorage"/>.
/// </summary>
/// <param name="jobTypes"><see cref="IJobTypes"/> that knows about <see cref="JobType"/>.</param>
public sealed class JobStorage(IJobTypes jobTypes) : IJobStorage, IDisposable
{
    readonly ConcurrentDictionary<JobId, JobState> _jobs = new();
    readonly ReplaySubject<IEnumerable<JobState>> _subject = new(1);

    /// <inheritdoc/>
    public Task<Catch<JobState, JobError>> GetJob(JobId jobId)
    {
        try
        {
            return Task.FromResult<Catch<JobState, JobError>>(
                _jobs.TryGetValue(jobId, out var job) ? job.CopyForStorage() : JobError.NotFound);
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<JobState, JobError>>(ex);
        }
    }

    /// <inheritdoc/>
    public Task<Catch<bool>> IsGone(JobId jobId) => Task.FromResult<Catch<bool>>(!_jobs.ContainsKey(jobId));

    /// <inheritdoc/>
    public Task<Catch<JobType, JobError>> GetJobType(JobId jobId) => Task.FromResult<Catch<JobType, JobError>>(
        _jobs.TryGetValue(jobId, out var job) ? job.Type : JobError.NotFound);

    /// <inheritdoc/>
    public Task<Catch<IImmutableList<JobState>>> GetJobs(params JobStatus[] statuses) => ReadJobs(statuses, false);

    /// <inheritdoc/>
    public Task<Catch<IImmutableList<JobState>>> GetJobsExcludingFinalizedStops(params JobStatus[] statuses) => ReadJobs(statuses, true);

    /// <inheritdoc/>
    public Task<Catch<IImmutableList<JobState>>> GetJobs(JobQuery query)
    {
        try
        {
            var jobs = _jobs.Values.Where(job =>
                (query.Type is null || job.Type == query.Type) &&
                (query.Statuses.Count == 0 || query.Statuses.Contains(job.Status)) &&
                (query.CreatedBefore is null || job.Created < query.CreatedBefore))
                .OrderBy(job => job.Created)
                .ThenBy(job => job.Id)
                .Skip(Math.Max(0, query.Skip));
            var page = query.Take > 0 ? jobs.Take(query.Take) : jobs;
            return Task.FromResult<Catch<IImmutableList<JobState>>>(page.Select(job => job.CopyForStorage()).ToImmutableList());
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<IImmutableList<JobState>>>(ex);
        }
    }

    /// <inheritdoc/>
    public Catch<ISubject<IEnumerable<JobState>>> ObserveJobs(params JobStatus[] statuses)
    {
        try
        {
            PublishSnapshot();
            return Catch.Success<ISubject<IEnumerable<JobState>>>(_subject);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public Task<Catch> Remove(JobId jobId)
    {
        try
        {
            _jobs.TryRemove(jobId, out _);
            PublishSnapshot();
            return Task.FromResult(Catch.Success());
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch>(ex);
        }
    }

    /// <inheritdoc/>
    public Task<Catch<bool>> RemoveTerminal(JobId jobId) => RemoveTerminal(jobId, _ => true);

    /// <inheritdoc/>
    public Task<Catch<bool>> RemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore) =>
        RemoveTerminal(jobId, job => MatchesTerminalExecution(job, expectedExecutionId, createdBefore));

    /// <inheritdoc/>
    public Task<Catch<bool>> RemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore, int expectedStatusChanges) =>
        expectedStatusChanges < 0
            ? Task.FromResult(Catch.Success(false))
            : RemoveTerminal(jobId, job => job.StatusChanges.Count == expectedStatusChanges && MatchesTerminalExecution(job, expectedExecutionId, createdBefore));

    /// <inheritdoc/>
    public Task<Catch<bool>> TryReopenFailed<TJobState>(JobId jobId, Guid? expectedExecutionId, TJobState reopened) =>
        TryReopen(jobId, expectedExecutionId, JobStatus.Failed, reopened);

    /// <inheritdoc/>
    public Task<Catch<bool>> TryReopen<TJobState>(JobId jobId, Guid? expectedExecutionId, JobStatus expectedStatus, TJobState reopened)
    {
        try
        {
            var replacement = ((JobState)(object)reopened!).CopyForStorage();
            while (_jobs.TryGetValue(jobId, out var job) && job.Status == expectedStatus && job.ExecutionId == expectedExecutionId)
            {
                if (_jobs.TryUpdate(jobId, replacement, job))
                {
                    PublishSnapshot();
                    return Task.FromResult<Catch<bool>>(true);
                }
            }

            return Task.FromResult<Catch<bool>>(false);
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<bool>>(ex);
        }
    }

    /// <inheritdoc/>
    public Task<Catch<TJobState, JobError>> Read<TJobState>(JobId jobId)
    {
        try
        {
            if (JobStateType.Verify(typeof(TJobState)).TryGetError(out var error))
            {
                return Task.FromResult<Catch<TJobState, JobError>>(error);
            }

            if (_jobs.TryGetValue(jobId, out var job) && job is TJobState)
            {
                return Task.FromResult<Catch<TJobState, JobError>>((TJobState)(object)job.CopyForStorage());
            }

            return Task.FromResult<Catch<TJobState, JobError>>(JobError.NotFound);
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<TJobState, JobError>>(ex);
        }
    }

    /// <inheritdoc/>
    public Task<Catch<None, JobError>> Save<TJobState>(JobId jobId, TJobState state)
    {
        try
        {
            if (JobStateType.Verify(typeof(TJobState)).TryGetError(out var error))
            {
                return Task.FromResult<Catch<None, JobError>>(error);
            }

            _jobs[jobId] = (state as JobState)!.CopyForStorage();
            PublishSnapshot();
            return Task.FromResult<Catch<None, JobError>>(default(None));
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<None, JobError>>(ex);
        }
    }

    /// <inheritdoc/>
    public Task<Catch<IImmutableList<TJobState>, JobError>> GetJobs<TJobType, TJobState>(params JobStatus[] statuses)
    {
        try
        {
            if (JobStateType.Verify(typeof(TJobState)).TryGetError(out var error))
            {
                return Task.FromResult<Catch<IImmutableList<TJobState>, JobError>>(error);
            }

            if (jobTypes.GetFor(typeof(TJobType)).TryPickT1(out _, out var jobType))
            {
                return Task.FromResult<Catch<IImmutableList<TJobState>, JobError>>(JobError.TypeIsNotAssociatedWithAJobType);
            }

            var jobs = FilterByStatus(_jobs.Values.Where(_ => _.Type == jobType), statuses)
                .Select(job => job.CopyForStorage())
                .OfType<TJobState>()
                .ToImmutableList();

            return Task.FromResult<Catch<IImmutableList<TJobState>, JobError>>(jobs);
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<IImmutableList<TJobState>, JobError>>(ex);
        }
    }

    /// <inheritdoc/>
    public void Dispose() => _subject.Dispose();

    static IEnumerable<JobState> FilterByStatus(IEnumerable<JobState> jobs, JobStatus[] statuses) =>
        statuses.Length == 0 ? jobs : jobs.Where(_ => statuses.Contains(_.Status));

    static bool IsTerminal(JobStatus status) => status is JobStatus.CompletedSuccessfully or JobStatus.CompletedWithFailures or JobStatus.Failed;

    static bool MatchesTerminalExecution(JobState job, Guid? expectedExecutionId, DateTimeOffset? createdBefore) =>
        job.ExecutionId == expectedExecutionId && (createdBefore is null || job.Created < createdBefore);

    Task<Catch<bool>> RemoveTerminal(JobId jobId, Func<JobState, bool> matches)
    {
        try
        {
            if (!_jobs.TryGetValue(jobId, out var job) || !IsTerminal(job.Status) || !matches(job))
            {
                return Task.FromResult<Catch<bool>>(false);
            }
            var removed = ((ICollection<KeyValuePair<JobId, JobState>>)_jobs).Remove(new(jobId, job));
            if (removed)
            {
                PublishSnapshot();
            }
            return Task.FromResult<Catch<bool>>(removed);
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<bool>>(ex);
        }
    }

    Task<Catch<IImmutableList<JobState>>> ReadJobs(JobStatus[] statuses, bool excludeFinalizedStops)
    {
        try
        {
            var jobs = FilterByStatus(_jobs.Values, statuses);
            var result = excludeFinalizedStops
                ? jobs.Where(job => !(job.Status is JobStatus.Stopped && job.StopFinalized))
                : jobs;
            return Task.FromResult<Catch<IImmutableList<JobState>>>(result.Select(job => job.CopyForStorage()).ToImmutableList());
        }
        catch (Exception ex)
        {
            return Task.FromResult<Catch<IImmutableList<JobState>>>(ex);
        }
    }

    void PublishSnapshot() => _subject.OnNext([.. _jobs.Values.Select(job => job.CopyForStorage())]);
}
