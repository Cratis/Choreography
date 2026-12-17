// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.EntityFrameworkCore;

namespace Cratis.Choreography.Storage.Sql.Jobs;

/// <summary>
/// Stores and fences dispatch records using SQL conditional updates.
/// </summary>
/// <param name="contextFactory">Creates the database context for the scope.</param>
public class JobStepDispatchStorage(Func<JobsDbContext> contextFactory) : IJobStepDispatchStorage
{
    /// <inheritdoc/>
    public Task<Catch<bool>> RecordDispatch(JobId jobId, Guid executionId, JobStepId stepId, int attempt, int stage = 0) =>
        Execute(async context =>
        {
            var row = Step(context, jobId, executionId, stepId);
            if (attempt > 1 && await Advance(row, attempt) > 0)
            {
                return true;
            }

            var existing = await row.Select(_ => (int?)_.Attempt).SingleOrDefaultAsync();
            if (existing is { } current)
            {
                return current == attempt || (current < attempt && await Advance(row, attempt) > 0);
            }

            var created = new JobStepDispatch { JobId = jobId.Value, ExecutionId = executionId, StepId = stepId.Value, Attempt = attempt, Stage = stage };
            context.JobStepDispatch.Add(created);
            try
            {
                await context.SaveChangesAsync();
                return true;
            }
            catch (DbUpdateException)
            {
                // A concurrent first dispatch could have inserted the record after our read.
                context.Entry(created).State = EntityState.Detached;
                if (await Advance(row, attempt) > 0)
                {
                    return true;
                }
                existing = await row.Select(_ => (int?)_.Attempt).SingleOrDefaultAsync();
                if (existing is null)
                {
                    throw;
                }
                return existing == attempt;
            }
        });

    /// <inheritdoc/>
    public Task<Catch> RecordConfirmed(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        ExecuteCommand(context => Current(context, jobId, executionId, stepId, attempt)
            .Where(_ => !_.Confirmed).ExecuteUpdateAsync(update => update.SetProperty(_ => _.Confirmed, true)));

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordOutcome(JobId jobId, Guid executionId, JobStepId stepId, int attempt, JobStepDispatchOutcome outcome, string? result) =>
        Execute(async context => await Current(context, jobId, executionId, stepId, attempt)
            .Where(_ => _.Outcome == null)
            .ExecuteUpdateAsync(update => update.SetProperty(_ => _.Outcome, (JobStepDispatchOutcome?)outcome).SetProperty(_ => _.Result, result)) > 0);

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordCounted(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Execute(async context => await Current(context, jobId, executionId, stepId, attempt)
            .Where(_ => _.Outcome != null && !_.Counted)
            .ExecuteUpdateAsync(update => update.SetProperty(_ => _.Counted, true)) > 0);

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyList<JobStepDispatchRecord>>> Read(JobId jobId, Guid executionId) =>
        Execute<IReadOnlyList<JobStepDispatchRecord>>(async context => await Execution(context, jobId, executionId)
            .Select(_ => new JobStepDispatchRecord(new JobStepId(_.StepId), _.Attempt, _.Confirmed, _.Outcome, _.Result, _.Counted, _.Stage, _.PreviousOutcome)).ToListAsync());

    /// <inheritdoc/>
    public Task<Catch<JobStepDispatchRecord?>> ReadStep(JobId jobId, Guid executionId, JobStepId stepId) =>
        Execute<JobStepDispatchRecord?>(context => Step(context, jobId, executionId, stepId)
            .Select(_ => new JobStepDispatchRecord(new JobStepId(_.StepId), _.Attempt, _.Confirmed, _.Outcome, _.Result, _.Counted, _.Stage, _.PreviousOutcome)).SingleOrDefaultAsync());

    /// <inheritdoc/>
    public Task<Catch> RemoveForExecution(JobId jobId, Guid executionId) =>
        ExecuteCommand(context => Execution(context, jobId, executionId).ExecuteDeleteAsync());

    /// <inheritdoc/>
    public Task<Catch> RemoveForJob(JobId jobId) =>
        ExecuteCommand(context => context.JobStepDispatch.Where(_ => _.JobId == jobId.Value).ExecuteDeleteAsync());

    static IQueryable<JobStepDispatch> Execution(JobsDbContext context, JobId jobId, Guid executionId) =>
        context.JobStepDispatch.Where(_ => _.JobId == jobId.Value && _.ExecutionId == executionId);

    static IQueryable<JobStepDispatch> Step(JobsDbContext context, JobId jobId, Guid executionId, JobStepId stepId) =>
        Execution(context, jobId, executionId).Where(_ => _.StepId == stepId.Value);

    static IQueryable<JobStepDispatch> Current(JobsDbContext context, JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Step(context, jobId, executionId, stepId).Where(_ => _.Attempt == attempt);

    static Task<int> Advance(IQueryable<JobStepDispatch> row, int attempt) =>
        row.Where(_ => _.Attempt < attempt).ExecuteUpdateAsync(update => update
            .SetProperty(_ => _.Attempt, attempt)
            .SetProperty(_ => _.Confirmed, false)
            .SetProperty(_ => _.PreviousOutcome, _ => _.Outcome)
            .SetProperty(_ => _.Outcome, (JobStepDispatchOutcome?)null)
            .SetProperty(_ => _.Result, (string?)null)
            .SetProperty(_ => _.Counted, false));

    async Task<Catch<T>> Execute<T>(Func<JobsDbContext, Task<T>> action)
    {
        try
        {
            await using var context = contextFactory();
            return Catch<T>.Success(await action(context));
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    async Task<Catch> ExecuteCommand(Func<JobsDbContext, Task<int>> action)
    {
        var result = await Execute(action);
        return result.TryGetException(out var exception) ? exception : Catch.Success();
    }
}
