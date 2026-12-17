// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs;

/// <summary>
/// Stores a job's execution fence and dispatch records together so a standalone MongoDB can update them atomically.
/// </summary>
/// <param name="database">The database for this scope.</param>
/// <param name="retry">The transient retry policy for storage operations.</param>
public class JobStepDispatchStorage(IMongoDatabase database, TransientRetry retry) : IJobStepDispatchStorage
{
    const string ActiveExecution = "activeExecution";
    const string Executions = "executions";
    const string Stage = "stage";
    const string Attempt = "attempt";
    const string Confirmed = "confirmed";
    const string Outcome = "outcome";
    const string PreviousOutcome = "previousOutcome";
    const string Result = "result";
    const string Counted = "counted";

    static readonly FilterDefinitionBuilder<BsonDocument> _filter = Builders<BsonDocument>.Filter;
    static readonly UpdateDefinitionBuilder<BsonDocument> _update = Builders<BsonDocument>.Update;

    IMongoCollection<BsonDocument> Collection => database.GetCollection<BsonDocument>(WellKnownCollectionNames.JobStepDispatch);

    /// <inheritdoc/>
    public Task<Catch<bool>> SetActiveExecution(JobId jobId, Guid executionId) => Execute("activating a dispatch execution", async () =>
    {
        var execution = executionId.ToString("N");
        var allowed = ForJob(jobId) & (_filter.Eq(ActiveExecution, execution) | _filter.Eq(ActiveExecution, BsonNull.Value));
        var activate = _update.Set(ActiveExecution, execution);
        try
        {
            var result = await Collection.UpdateOneAsync(allowed, activate, new UpdateOptions { IsUpsert = true }).ConfigureAwait(false);
            return result.MatchedCount == 1 || result.UpsertedId is not null;
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            // A marker already exists. Retry only the conditional update, without trying to insert again.
            return (await Collection.UpdateOneAsync(allowed, activate).ConfigureAwait(false)).MatchedCount == 1;
        }
    });

    /// <inheritdoc/>
    public Task<Catch> FenceExecution(JobId jobId, Guid executionId) => Command("fencing a dispatch execution", () =>
        Collection.UpdateOneAsync(Active(jobId, executionId), _update.Set(ActiveExecution, BsonNull.Value)));

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordDispatch(JobId jobId, Guid executionId, JobStepId stepId, int attempt, int stage = 0) =>
        Execute("recording step dispatch", async () =>
        {
            var path = StepPath(executionId, stepId);
            var attemptPath = $"{path}.{Attempt}";
            var current = Active(jobId, executionId) & (_filter.Exists(attemptPath, false) | _filter.Lte(attemptPath, attempt));
            return (await Collection.UpdateOneAsync(current, BuildDispatchUpdate(path, attempt, stage)).ConfigureAwait(false)).MatchedCount == 1;
        });

    /// <inheritdoc/>
    public Task<Catch> RecordConfirmed(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Command("confirming step dispatch", () => Collection.UpdateOneAsync(
            Current(jobId, executionId, stepId, attempt),
            _update.Set($"{StepPath(executionId, stepId)}.{Confirmed}", true)));

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordOutcome(JobId jobId, Guid executionId, JobStepId stepId, int attempt, JobStepDispatchOutcome outcome, string? result) =>
        Execute("recording step outcome", async () =>
        {
            var path = StepPath(executionId, stepId);
            return (await Collection.UpdateOneAsync(
                Current(jobId, executionId, stepId, attempt) & _filter.Eq($"{path}.{Outcome}", BsonNull.Value),
                _update.Set($"{path}.{Outcome}", (int)outcome).Set($"{path}.{Result}", result)).ConfigureAwait(false)).ModifiedCount == 1;
        });

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordCounted(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Execute("checkpointing a step outcome", async () =>
        {
            var path = StepPath(executionId, stepId);
            var countable = _filter.Ne($"{path}.{Outcome}", BsonNull.Value) & _filter.Eq($"{path}.{Counted}", false);
            return (await Collection.UpdateOneAsync(
                Current(jobId, executionId, stepId, attempt) & countable,
                _update.Set($"{path}.{Counted}", true)).ConfigureAwait(false)).ModifiedCount == 1;
        });

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyList<JobStepDispatchRecord>>> Read(JobId jobId, Guid executionId) =>
        Execute<IReadOnlyList<JobStepDispatchRecord>>("reading step dispatches", async () =>
        {
            var rows = await ReadPart(jobId, ExecutionPath(executionId)).ConfigureAwait(false);
            return rows is null ? [] : [.. rows.Select(row => ToRecord(new JobStepId(Guid.ParseExact(row.Name, "N")), row.Value.AsBsonDocument))];
        });

    /// <inheritdoc/>
    public Task<Catch<JobStepDispatchRecord?>> ReadStep(JobId jobId, Guid executionId, JobStepId stepId) =>
        Execute<JobStepDispatchRecord?>("reading a step dispatch", async () =>
        {
            var row = await ReadPart(jobId, StepPath(executionId, stepId)).ConfigureAwait(false);
            return row is null ? null : ToRecord(stepId, row);
        });

    /// <inheritdoc/>
    public Task<Catch> RemoveForExecution(JobId jobId, Guid executionId) => Command("removing step dispatches for an execution", () =>
    {
        var active = new BsonDocument("$cond", new BsonArray
        {
            new BsonDocument("$eq", new BsonArray { $"${ActiveExecution}", executionId.ToString("N") }), BsonNull.Value, $"${ActiveExecution}"
        });
        return Collection.UpdateOneAsync(ForJob(jobId), _update.Pipeline(PipelineDefinition<BsonDocument, BsonDocument>.Create(
            [new BsonDocument("$set", new BsonDocument(ActiveExecution, active)), new BsonDocument("$unset", ExecutionPath(executionId))])));
    });

    /// <inheritdoc/>
    public Task<Catch> RemoveForJob(JobId jobId) => Command("removing step dispatches for a job", () => Collection.DeleteOneAsync(ForJob(jobId)));

    static UpdateDefinition<BsonDocument> BuildDispatchUpdate(string path, int attempt, int stage)
    {
        var previousAttempt = new BsonDocument("$ifNull", new BsonArray { $"${path}.{Attempt}", 0 });
        var newer = new BsonDocument("$lt", new BsonArray { previousAttempt, attempt });
        BsonDocument WhenNewer(string field, BsonValue value) => new("$cond", new BsonArray { newer, value, $"${path}.{field}" });
        var changes = new BsonDocument("$set", new BsonDocument
        {
            { $"{path}.{Attempt}", WhenNewer(Attempt, attempt) },
            { $"{path}.{Stage}", WhenNewer(Stage, stage) },
            { $"{path}.{Confirmed}", WhenNewer(Confirmed, false) },
            { $"{path}.{PreviousOutcome}", WhenNewer(PreviousOutcome, new BsonDocument("$ifNull", new BsonArray { $"${path}.{Outcome}", BsonNull.Value })) },
            { $"{path}.{Outcome}", WhenNewer(Outcome, BsonNull.Value) },
            { $"{path}.{Result}", WhenNewer(Result, BsonNull.Value) },
            { $"{path}.{Counted}", WhenNewer(Counted, false) }
        });
        return _update.Pipeline(PipelineDefinition<BsonDocument, BsonDocument>.Create([changes]));
    }

    static JobStepDispatchRecord ToRecord(JobStepId stepId, BsonDocument row) => new(
        stepId,
        row[Attempt].AsInt32,
        row[Confirmed].AsBoolean,
        ReadOutcome(row, Outcome),
        row[Result].IsBsonNull ? null : row[Result].AsString,
        row[Counted].AsBoolean,
        row[Stage].AsInt32,
        ReadOutcome(row, PreviousOutcome));

    static JobStepDispatchOutcome? ReadOutcome(BsonDocument row, string field) =>
        row[field].IsBsonNull ? null : (JobStepDispatchOutcome)row[field].AsInt32;

    static string ExecutionPath(Guid executionId) => $"{Executions}.{executionId:N}";

    static string StepPath(Guid executionId, JobStepId stepId) => $"{ExecutionPath(executionId)}.{stepId.Value:N}";

    static FilterDefinition<BsonDocument> ForJob(JobId jobId) => _filter.Eq("_id", $"job:{jobId.Value:N}");

    static FilterDefinition<BsonDocument> Active(JobId jobId, Guid executionId) =>
        ForJob(jobId) & _filter.Eq(ActiveExecution, executionId.ToString("N"));

    static FilterDefinition<BsonDocument> Current(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Active(jobId, executionId) & _filter.Eq($"{StepPath(executionId, stepId)}.{Attempt}", attempt);

    async Task<BsonDocument?> ReadPart(JobId jobId, string path)
    {
        var row = await Collection.Find(ForJob(jobId)).Project<BsonDocument>(Builders<BsonDocument>.Projection.Include(path))
            .FirstOrDefaultAsync().ConfigureAwait(false);
        foreach (var segment in path.Split('.'))
        {
            row = row is not null && row.TryGetValue(segment, out var value) ? value.AsBsonDocument : null;
        }
        return row;
    }

    async Task<Catch<T>> Execute<T>(string operation, Func<Task<T>> action)
    {
        try
        {
            return Catch<T>.Success(await retry.Execute(operation, action).ConfigureAwait(false));
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    async Task<Catch> Command<T>(string operation, Func<Task<T>> action)
    {
        var result = await Execute(operation, action).ConfigureAwait(false);
        return result.TryGetException(out var exception) ? exception : Catch.Success();
    }
}
