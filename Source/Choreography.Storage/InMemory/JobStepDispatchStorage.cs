// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Storage.InMemory;

/// <summary>
/// Stores the latest step dispatch attempts in memory.
/// </summary>
public class JobStepDispatchStorage : IJobStepDispatchStorage
{
    readonly Lock _gate = new();
    readonly Dictionary<JobId, Guid> _activeExecutions = [];
    readonly Dictionary<(JobId Job, Guid Execution, JobStepId Step), JobStepDispatchRecord> _records = [];

    /// <inheritdoc/>
    public Task<Catch<bool>> SetActiveExecution(JobId jobId, Guid executionId)
    {
        lock (_gate)
        {
            if (HasOtherExecution(jobId, executionId))
            {
                return Task.FromResult(Catch<bool>.Success(false));
            }

            _activeExecutions[jobId] = executionId;
            return Task.FromResult(Catch<bool>.Success(true));
        }
    }

    /// <inheritdoc/>
    public Task<Catch> FenceExecution(JobId jobId, Guid executionId)
    {
        lock (_gate)
        {
            if (IsActive(jobId, executionId))
            {
                _activeExecutions.Remove(jobId);
            }
            return Task.FromResult(Catch.Success());
        }
    }

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordDispatch(JobId jobId, Guid executionId, JobStepId stepId, int attempt, int stage = 0)
    {
        lock (_gate)
        {
            if (!IsActive(jobId, executionId))
            {
                return Task.FromResult(Catch<bool>.Success(false));
            }

            var key = (jobId, executionId, stepId);
            if (!_records.TryGetValue(key, out var record) || record.Attempt < attempt)
            {
                _records[key] = new(stepId, attempt, false, null, null, false, stage, record?.Outcome);
                return Task.FromResult(Catch<bool>.Success(true));
            }

            return Task.FromResult(Catch<bool>.Success(record.Attempt == attempt));
        }
    }

    /// <inheritdoc/>
    public Task<Catch> RecordConfirmed(JobId jobId, Guid executionId, JobStepId stepId, int attempt)
    {
        Update(jobId, executionId, stepId, attempt, record => record with { Confirmed = true });
        return Task.FromResult(Catch.Success());
    }

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordOutcome(JobId jobId, Guid executionId, JobStepId stepId, int attempt, JobStepDispatchOutcome outcome, string? result) =>
        Task.FromResult(Catch<bool>.Success(Update(jobId, executionId, stepId, attempt, record =>
            record.Outcome is null ? record with { Outcome = outcome, Result = result } : null)));

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordCounted(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Task.FromResult(Catch<bool>.Success(Update(jobId, executionId, stepId, attempt, record =>
            record.Outcome is not null && !record.Counted ? record with { Counted = true } : null)));

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyList<JobStepDispatchRecord>>> Read(JobId jobId, Guid executionId)
    {
        lock (_gate)
        {
            return Task.FromResult(Catch<IReadOnlyList<JobStepDispatchRecord>>.Success(
                [.. _records.Where(_ => _.Key.Job == jobId && _.Key.Execution == executionId).Select(_ => _.Value)]));
        }
    }

    /// <inheritdoc/>
    public Task<Catch<JobStepDispatchRecord?>> ReadStep(JobId jobId, Guid executionId, JobStepId stepId)
    {
        lock (_gate)
        {
            return Task.FromResult(Catch<JobStepDispatchRecord?>.Success(_records.GetValueOrDefault((jobId, executionId, stepId))));
        }
    }

    /// <inheritdoc/>
    public Task<Catch> RemoveForExecution(JobId jobId, Guid executionId) => Remove(jobId, executionId);

    /// <inheritdoc/>
    public Task<Catch> RemoveForJob(JobId jobId) => Remove(jobId, null);

    bool IsActive(JobId jobId, Guid executionId) => _activeExecutions.TryGetValue(jobId, out var active) && active == executionId;

    bool HasOtherExecution(JobId jobId, Guid executionId) => _activeExecutions.TryGetValue(jobId, out var active) && active != executionId;

    bool Update(JobId jobId, Guid executionId, JobStepId stepId, int attempt, Func<JobStepDispatchRecord, JobStepDispatchRecord?> update)
    {
        lock (_gate)
        {
            if (!IsActive(jobId, executionId))
            {
                return false;
            }

            var key = (jobId, executionId, stepId);
            if (!_records.TryGetValue(key, out var record) || record.Attempt != attempt || update(record) is not { } updated)
            {
                return false;
            }

            _records[key] = updated;
            return true;
        }
    }

    Task<Catch> Remove(JobId jobId, Guid? executionId)
    {
        lock (_gate)
        {
            if (executionId is null || IsActive(jobId, executionId.Value))
            {
                _activeExecutions.Remove(jobId);
            }

            foreach (var key in _records.Keys.Where(_ => _.Job == jobId && (executionId is null || _.Execution == executionId)).ToArray())
            {
                _records.Remove(key);
            }
        }

        return Task.FromResult(Catch.Success());
    }
}
