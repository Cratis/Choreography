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
    public Task<Catch<bool>> SetActiveExecution(JobId jobId, Guid executionId) => Execute(async context =>
    {
        var marker = Markers(context, jobId);
        if (await Activate(marker, executionId) > 0)
        {
            return true;
        }
        if (await marker.AnyAsync())
        {
            return false;
        }

        var created = new JobDispatchExecution { JobId = jobId.Value, ExecutionId = executionId, Active = true };
        context.JobDispatchExecutions.Add(created);
        try
        {
            await context.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            // A racing initializer can insert the marker. Never overwrite another active execution.
            if (!await marker.AnyAsync())
            {
                throw;
            }
            return await Activate(marker, executionId) > 0;
        }
    });

    /// <inheritdoc/>
    public async Task<Catch> FenceExecution(JobId jobId, Guid executionId) => AsCommand(await Execute(context => Markers(context, jobId)
        .Where(_ => _.ExecutionId == executionId && _.Active).ExecuteUpdateAsync(update => update.SetProperty(_ => _.Active, false))));

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordDispatch(JobId jobId, Guid executionId, JobStepId stepId, int attempt, int stage = 0) =>
        ExecuteActive(jobId, executionId, false, async context =>
        {
            var row = Step(context, jobId, executionId, stepId);
            var existing = await row.Select(_ => (int?)_.Attempt).SingleOrDefaultAsync();
            if (existing is { } current)
            {
                return current == attempt || (current < attempt && await Advance(row, attempt) > 0);
            }

            context.JobStepDispatch.Add(new JobStepDispatch { JobId = jobId.Value, ExecutionId = executionId, StepId = stepId.Value, Attempt = attempt, Stage = stage });
            await context.SaveChangesAsync();
            return true;
        });

    /// <inheritdoc/>
    public async Task<Catch> RecordConfirmed(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        AsCommand(await ExecuteActive(jobId, executionId, 0, context => Current(context, jobId, executionId, stepId, attempt)
            .Where(_ => !_.Confirmed).ExecuteUpdateAsync(update => update.SetProperty(_ => _.Confirmed, true))));

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordOutcome(JobId jobId, Guid executionId, JobStepId stepId, int attempt, JobStepDispatchOutcome outcome, string? result) =>
        ExecuteActive(jobId, executionId, false, async context => await Current(context, jobId, executionId, stepId, attempt)
            .Where(_ => _.Outcome == null)
            .ExecuteUpdateAsync(update => update.SetProperty(_ => _.Outcome, (JobStepDispatchOutcome?)outcome).SetProperty(_ => _.Result, result)) > 0);

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordCounted(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        ExecuteActive(jobId, executionId, false, async context => await Current(context, jobId, executionId, stepId, attempt)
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
        Remove(jobId, executionId);

    /// <inheritdoc/>
    public Task<Catch> RemoveForJob(JobId jobId) =>
        Remove(jobId, null);

    static Catch AsCommand(Catch<int> result) => result.TryGetException(out var exception) ? exception : Catch.Success();

    static IQueryable<JobDispatchExecution> Markers(JobsDbContext context, JobId jobId) => context.JobDispatchExecutions.Where(_ => _.JobId == jobId.Value);

    static Task<int> Activate(IQueryable<JobDispatchExecution> marker, Guid executionId) => marker
        .Where(_ => !_.Active || _.ExecutionId == executionId)
        .ExecuteUpdateAsync(update => update.SetProperty(_ => _.ExecutionId, executionId).SetProperty(_ => _.Active, true));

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

    static Task<T> InTransaction<T>(JobsDbContext context, Func<Task<T>> action) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            context.ChangeTracker.Clear();
            await using var transaction = await context.Database.BeginTransactionAsync();
            var result = await action();
            await transaction.CommitAsync();
            return result;
        });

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

    Task<Catch<T>> ExecuteActive<T>(JobId jobId, Guid executionId, T rejected, Func<JobsDbContext, Task<T>> action) =>
        Execute(context => InTransaction(context, async () =>
        {
            // Take a write lock on the marker until the journal update commits, including on MVCC providers.
            var locked = await Markers(context, jobId).Where(_ => _.Active && _.ExecutionId == executionId)
                .ExecuteUpdateAsync(update => update.SetProperty(_ => _.Active, true));
            return locked == 1 ? await action(context) : rejected;
        }));

    async Task<Catch> Remove(JobId jobId, Guid? executionId) => AsCommand(await Execute(context => InTransaction(context, async () =>
    {
        var markers = Markers(context, jobId);
        var dispatches = context.JobStepDispatch.Where(_ => _.JobId == jobId.Value);
        if (executionId is { } execution)
        {
            markers = markers.Where(_ => _.ExecutionId == execution);
            dispatches = dispatches.Where(_ => _.ExecutionId == execution);
        }
        await markers.ExecuteDeleteAsync();
        return await dispatches.ExecuteDeleteAsync();
    })));
}
