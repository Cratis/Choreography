// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs;

/// <summary>
/// Stores the latest step dispatch attempt as one MongoDB document.
/// </summary>
/// <param name="database">The database for this scope.</param>
/// <param name="retry">The transient retry policy for storage operations.</param>
public class JobStepDispatchStorage(IMongoDatabase database, TransientRetry retry) : IJobStepDispatchStorage
{
    const string Id = "_id";
    const string Job = "jobId";
    const string Execution = "executionId";
    const string Step = "stepId";
    const string Stage = "stage";
    const string Attempt = "attempt";
    const string Confirmed = "confirmed";
    const string Outcome = "outcome";
    const string PreviousOutcome = "previousOutcome";
    const string Result = "result";
    const string Counted = "counted";

    static readonly FilterDefinitionBuilder<BsonDocument> _filter = Builders<BsonDocument>.Filter;
    static readonly UpdateDefinitionBuilder<BsonDocument> _update = Builders<BsonDocument>.Update;
    readonly ConcurrentDictionary<string, byte> _indexes = new();

    IMongoCollection<BsonDocument> Collection => database.GetCollection<BsonDocument>(WellKnownCollectionNames.JobStepDispatch);

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordDispatch(JobId jobId, Guid executionId, JobStepId stepId, int attempt, int stage = 0) =>
        Execute("recording step dispatch", async () =>
        {
            // Match the identity even when the attempt is unchanged or stale. The document update replaces
            // the attempt and resets its fields together, without an intervening delete or overwrite of a resend.
            var newer = new BsonDocument("$lt", new BsonArray { new BsonDocument("$ifNull", new BsonArray { $"${Attempt}", 0 }), attempt });
            BsonDocument WhenNewer(string field, BsonValue value) => new("$cond", new BsonArray { newer, value, $"${field}" });
            var changes = new BsonDocument("$set", new BsonDocument
            {
                { Attempt, WhenNewer(Attempt, attempt) },
                { Stage, WhenNewer(Stage, stage) },
                { Confirmed, WhenNewer(Confirmed, false) },
                { PreviousOutcome, WhenNewer(PreviousOutcome, new BsonDocument("$ifNull", new BsonArray { $"${Outcome}", BsonNull.Value })) },
                { Outcome, WhenNewer(Outcome, BsonNull.Value) },
                { Result, WhenNewer(Result, BsonNull.Value) },
                { Counted, WhenNewer(Counted, false) }
            });
            var filter = Identity(jobId, executionId, stepId) & ForExecution(jobId, executionId) & _filter.Eq(Step, stepId.Value.ToString("N"));
            var update = _update.Pipeline(PipelineDefinition<BsonDocument, BsonDocument>.Create([changes]));
            var options = new FindOneAndUpdateOptions<BsonDocument> { IsUpsert = true, ReturnDocument = ReturnDocument.After };
            BsonDocument row;
            try
            {
                row = await Collection.FindOneAndUpdateAsync(filter, update, options).ConfigureAwait(false);
            }
            catch (MongoCommandException exception) when (exception.Code == 11000)
            {
                // A competing first upsert won the unique identity. Retry the conditional update, not the insert.
                options.IsUpsert = false;
                row = await Collection.FindOneAndUpdateAsync(filter, update, options).ConfigureAwait(false);
            }
            return row is not null && row[Attempt].AsInt32 == attempt;
        });

    /// <inheritdoc/>
    public Task<Catch> RecordConfirmed(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Command("confirming step dispatch", () => Collection.UpdateOneAsync(Current(jobId, executionId, stepId, attempt), _update.Set(Confirmed, true)));

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordOutcome(JobId jobId, Guid executionId, JobStepId stepId, int attempt, JobStepDispatchOutcome outcome, string? result) =>
        Execute("recording step outcome", async () => (await Collection.UpdateOneAsync(
            Current(jobId, executionId, stepId, attempt) & _filter.Eq(Outcome, BsonNull.Value),
            _update.Set(Outcome, (int)outcome).Set(Result, result)).ConfigureAwait(false)).ModifiedCount == 1);

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordCounted(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Execute("checkpointing a step outcome", async () => (await Collection.UpdateOneAsync(
            Current(jobId, executionId, stepId, attempt) & _filter.Ne(Outcome, BsonNull.Value) & _filter.Eq(Counted, false),
            _update.Set(Counted, true)).ConfigureAwait(false)).ModifiedCount == 1);

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyList<JobStepDispatchRecord>>> Read(JobId jobId, Guid executionId) =>
        Execute<IReadOnlyList<JobStepDispatchRecord>>("reading step dispatches", async () =>
        {
            var rows = await Collection.Find(ForExecution(jobId, executionId)).ToListAsync().ConfigureAwait(false);
            return [.. rows.Select(ToRecord)];
        });

    /// <inheritdoc/>
    public Task<Catch<JobStepDispatchRecord?>> ReadStep(JobId jobId, Guid executionId, JobStepId stepId) =>
        Execute<JobStepDispatchRecord?>("reading a step dispatch", async () =>
        {
            var row = await Collection.Find(Identity(jobId, executionId, stepId)).FirstOrDefaultAsync().ConfigureAwait(false);
            return row is null ? null : ToRecord(row);
        });

    /// <inheritdoc/>
    public Task<Catch> RemoveForExecution(JobId jobId, Guid executionId) =>
        Command("removing step dispatches for an execution", () => Collection.DeleteManyAsync(ForExecution(jobId, executionId)));

    /// <inheritdoc/>
    public Task<Catch> RemoveForJob(JobId jobId) =>
        Command("removing step dispatches for a job", () => Collection.DeleteManyAsync(_filter.Eq(Job, jobId.Value.ToString("N"))));

    static JobStepDispatchRecord ToRecord(BsonDocument row) => new(
        new JobStepId(Guid.ParseExact(row[Step].AsString, "N")),
        row[Attempt].AsInt32,
        row[Confirmed].AsBoolean,
        row[Outcome].IsBsonNull ? null : (JobStepDispatchOutcome)row[Outcome].AsInt32,
        row[Result].IsBsonNull ? null : row[Result].AsString,
        row[Counted].AsBoolean,
        row[Stage].AsInt32,
        row[PreviousOutcome].IsBsonNull ? null : (JobStepDispatchOutcome)row[PreviousOutcome].AsInt32);

    static FilterDefinition<BsonDocument> ForExecution(JobId jobId, Guid executionId) =>
        _filter.Eq(Job, jobId.Value.ToString("N")) & _filter.Eq(Execution, executionId.ToString("N"));

    static FilterDefinition<BsonDocument> Identity(JobId jobId, Guid executionId, JobStepId stepId) =>
        _filter.Eq(Id, $"{jobId.Value:N}/{executionId:N}/{stepId.Value:N}");

    static FilterDefinition<BsonDocument> Current(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Identity(jobId, executionId, stepId) & _filter.Eq(Attempt, attempt);

    async Task<Catch<T>> Execute<T>(string operation, Func<Task<T>> action)
    {
        try
        {
            await Collection.EnsureIndexesOnceAsync(_indexes, new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending(Job).Ascending(Execution), new() { Name = "job-execution" })).ConfigureAwait(false);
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
