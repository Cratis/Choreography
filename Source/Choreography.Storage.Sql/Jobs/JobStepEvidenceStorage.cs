// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.EntityFrameworkCore;

namespace Cratis.Choreography.Storage.Sql.Jobs;

/// <summary>
/// Represents an implementation of <see cref="IJobStepEvidenceStorage"/> using SQL.
/// </summary>
/// <param name="contextFactory">Factory creating the <see cref="JobsDbContext"/> for the scope and namespace being stored for.</param>
public class JobStepEvidenceStorage(Func<JobsDbContext> contextFactory) : IJobStepEvidenceStorage
{
    const int ChunkSize = 500;

    /// <inheritdoc/>
    public async Task<Catch> RecordPlan(JobId jobId, Guid executionId, IReadOnlyCollection<(JobStepId Id, JobStepStage Stage)> steps)
    {
        try
        {
            await using var dbContext = contextFactory();
            var existing = (await dbContext.JobStepEvidence
                .Where(_ => _.JobId == jobId.Value && _.ExecutionId == executionId)
                .Select(_ => _.JobStepId)
                .ToListAsync()).ToHashSet();
            var missing = steps.Where(_ => !existing.Contains(_.Id.Value)).DistinctBy(_ => _.Id).ToList();
            foreach (var chunk in missing.Chunk(ChunkSize))
            {
                dbContext.JobStepEvidence.AddRange(chunk.Select(step => new JobStepEvidence
                {
                    JobId = jobId.Value,
                    ExecutionId = executionId,
                    JobStepId = step.Id.Value,
                    Stage = step.Stage.Value,
                    Succeeded = false
                }));
                await dbContext.SaveChangesAsync();
                dbContext.ChangeTracker.Clear();
            }
            return Catch.Success();
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch> RecordSuccess(JobId jobId, Guid executionId, JobStepId jobStepId)
    {
        try
        {
            await using var dbContext = contextFactory();
            await dbContext.JobStepEvidence
                .Where(_ => _.JobId == jobId.Value && _.ExecutionId == executionId && _.JobStepId == jobStepId.Value)
                .ExecuteUpdateAsync(update => update.SetProperty(_ => _.Succeeded, true));
            return Catch.Success();
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<bool>> HasSucceeded(JobId jobId, Guid executionId, JobStepId jobStepId)
    {
        try
        {
            await using var dbContext = contextFactory();
            return await dbContext.JobStepEvidence.AnyAsync(row =>
                row.JobId == jobId.Value && row.ExecutionId == executionId && row.JobStepId == jobStepId.Value && row.Succeeded);
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<IReadOnlyList<JobStepEvidenceCount>>> Count(JobId jobId, Guid executionId)
    {
        try
        {
            await using var dbContext = contextFactory();
            var rows = await dbContext.JobStepEvidence
                .Where(_ => _.JobId == jobId.Value && _.ExecutionId == executionId)
                .GroupBy(_ => _.Stage)
                .Select(_ => new { Stage = _.Key, Planned = _.Count(), Succeeded = _.Count(e => e.Succeeded) })
                .ToListAsync();
            return Catch<IReadOnlyList<JobStepEvidenceCount>>.Success(
                [.. rows.OrderBy(_ => _.Stage).Select(_ => new JobStepEvidenceCount(new JobStepStage(_.Stage), _.Planned, _.Succeeded))]);
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch> RemoveForExecution(JobId jobId, Guid executionId)
    {
        try
        {
            await using var dbContext = contextFactory();
            await dbContext.JobStepEvidence.Where(_ => _.JobId == jobId.Value && _.ExecutionId == executionId).ExecuteDeleteAsync();
            return Catch.Success();
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch> RemoveForJob(JobId jobId)
    {
        try
        {
            await using var dbContext = contextFactory();
            await dbContext.JobStepEvidence.Where(_ => _.JobId == jobId.Value).ExecuteDeleteAsync();
            return Catch.Success();
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
