// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Storage.InMemory;

/// <summary>
/// Represents an in-memory implementation of <see cref="IJobStepEvidenceStorage"/>.
/// </summary>
public sealed class JobStepEvidenceStorage : IJobStepEvidenceStorage
{
    readonly Lock _lock = new();
    readonly Dictionary<(JobId Job, Guid Execution, JobStepId Step), (JobStepStage Stage, bool Succeeded)> _entries = [];

    /// <inheritdoc/>
    public Task<Catch> RecordPlan(JobId jobId, Guid executionId, IReadOnlyCollection<(JobStepId Id, JobStepStage Stage)> steps)
    {
        lock (_lock)
        {
            foreach (var (id, stage) in steps)
            {
                _entries.TryAdd((jobId, executionId, id), (stage, false));
            }
        }
        return Task.FromResult(Catch.Success());
    }

    /// <inheritdoc/>
    public Task<Catch> RecordSuccess(JobId jobId, Guid executionId, JobStepId jobStepId)
    {
        lock (_lock)
        {
            var key = (jobId, executionId, jobStepId);
            if (_entries.TryGetValue(key, out var entry))
            {
                _entries[key] = (entry.Stage, true);
            }
        }
        return Task.FromResult(Catch.Success());
    }

    /// <inheritdoc/>
    public Task<Catch<bool>> HasSucceeded(JobId jobId, Guid executionId, JobStepId jobStepId)
    {
        lock (_lock)
        {
            return Task.FromResult(Catch.Success(_entries.TryGetValue((jobId, executionId, jobStepId), out var entry) && entry.Succeeded));
        }
    }

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyList<JobStepEvidenceCount>>> Count(JobId jobId, Guid executionId)
    {
        lock (_lock)
        {
            var counts = _entries
                .Where(_ => _.Key.Job == jobId && _.Key.Execution == executionId)
                .GroupBy(_ => _.Value.Stage)
                .OrderBy(_ => _.Key.Value)
                .Select(_ => new JobStepEvidenceCount(_.Key, _.Count(), _.Count(entry => entry.Value.Succeeded)))
                .ToList();
            return Task.FromResult(Catch<IReadOnlyList<JobStepEvidenceCount>>.Success(counts));
        }
    }

    /// <inheritdoc/>
    public Task<Catch> RemoveForExecution(JobId jobId, Guid executionId)
    {
        lock (_lock)
        {
            foreach (var key in _entries.Keys.Where(_ => _.Job == jobId && _.Execution == executionId).ToList())
            {
                _entries.Remove(key);
            }
        }
        return Task.FromResult(Catch.Success());
    }

    /// <inheritdoc/>
    public Task<Catch> RemoveForJob(JobId jobId)
    {
        lock (_lock)
        {
            foreach (var key in _entries.Keys.Where(_ => _.Job == jobId).ToList())
            {
                _entries.Remove(key);
            }
        }
        return Task.FromResult(Catch.Success());
    }
}
