// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Text;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs;

/// <summary>
/// Stores the durable dispatch and result for each step in a separate document.
/// </summary>
/// <param name="database">The database for this scope.</param>
/// <param name="retry">The transient retry policy for storage operations.</param>
public partial class JobStepDispatchStorage(IMongoDatabase database, TransientRetry retry) : IJobStepDispatchStorage
{
    const string Id = "_id";
    const string Journal = "journal";
    const string Execution = "execution";
    const string Step = "step";
    const string Reservation = "reservation";
    const string ReservationExpires = "reservationExpires";
    const string FencedThrough = "fencedThrough";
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

    /// <summary>
    /// Gets the collection names for this storage partition.
    /// </summary>
    internal JobsCollectionNames Names { get; init; } = JobsCollectionNames.Default;

    IMongoCollection<BsonDocument> Collection => database.GetCollection<BsonDocument>(Names.JobStepDispatch)
        .WithReadPreference(ReadPreference.Primary).WithReadConcern(ReadConcern.Majority).WithWriteConcern(WriteConcern.WMajority);

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordDispatch(JobId jobId, Guid executionId, JobStepId stepId, int attempt, int stage = 0) =>
        Execute("recording step dispatch", async () =>
        {
            var marker = await ReadActiveMarker(jobId, executionId).ConfigureAwait(false);
            if (marker is null)
            {
                return false;
            }

            var step = ForStep(marker, executionId, stepId);
            var reservation = await ReserveStep(marker, executionId, stepId, step).ConfigureAwait(false);
            if (!await MarkerIsStillActive(jobId, marker).ConfigureAwait(false))
            {
                return false;
            }

            var current = ForWrite(step, marker, reservation) & _filter.Lte(Attempt, attempt);
            return (await Collection.UpdateOneAsync(current, BuildDispatchUpdate(attempt, stage)).ConfigureAwait(false)).MatchedCount == 1;
        });

    /// <inheritdoc/>
    public Task<Catch> RecordConfirmed(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Command("confirming step dispatch", () => UpdateCurrentStep(
            new(jobId, executionId, stepId, attempt),
            _filter.Empty,
            _update.Set(Confirmed, true)));

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordOutcome(JobId jobId, Guid executionId, JobStepId stepId, int attempt, JobStepDispatchOutcome outcome, string? result) =>
        Execute("recording step outcome", async () =>
        {
            // The fixed fields in a dispatch document need room alongside the UTF-8 result.
            const int maxResultBytes = (16 * 1024 * 1024) - 1024;
            var dispatch = new DispatchAttempt(jobId, executionId, stepId, attempt);
            if (result is not null && Encoding.UTF8.GetByteCount(result) > maxResultBytes)
            {
                await UpdateCurrentStep(
                    dispatch,
                    _filter.Eq(Outcome, BsonNull.Value),
                    _update.Set(Outcome, (int)JobStepDispatchOutcome.ResultTooLarge).Set(Result, (string?)null)).ConfigureAwait(false);
                return false;
            }

            return await UpdateCurrentStep(
                dispatch,
                _filter.Eq(Outcome, BsonNull.Value),
                _update.Set(Outcome, (int)outcome).Set(Result, result)).ConfigureAwait(false);
        });

    /// <inheritdoc/>
    public Task<Catch<bool>> RecordCounted(JobId jobId, Guid executionId, JobStepId stepId, int attempt) =>
        Execute("checkpointing a step outcome", () => UpdateCurrentStep(
            new(jobId, executionId, stepId, attempt),
            _filter.Ne(Outcome, BsonNull.Value) & _filter.Eq(Counted, false),
            _update.Set(Counted, true)));

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyList<JobStepDispatchRecord>>> Read(JobId jobId, Guid executionId) =>
        Execute("reading step dispatches", () => ReadForJob<IReadOnlyList<JobStepDispatchRecord>>(jobId, [], async marker =>
        {
            var rows = await Collection.Find(ForExecution(marker, executionId) & _filter.Gt(Attempt, 0)).ToListAsync().ConfigureAwait(false);
            return rows.ConvertAll(ToRecord);
        }));

    /// <inheritdoc/>
    public Task<Catch<JobStepDispatchRecord?>> ReadStep(JobId jobId, Guid executionId, JobStepId stepId) =>
        Execute("reading a step dispatch", () => ReadForJob<JobStepDispatchRecord?>(jobId, null, async marker =>
        {
            var row = await Collection.Find(ForStep(marker, executionId, stepId) & _filter.Gt(Attempt, 0)).FirstOrDefaultAsync().ConfigureAwait(false);
            return row is null ? null : ToRecord(row);
        }));

    static FilterDefinition<BsonDocument> ForExecution(BsonDocument marker, Guid execution) =>
        _filter.Eq(Journal, marker[Journal]) & _filter.Eq(Execution, execution.ToString("N")) & _filter.Exists(Step);

    static FilterDefinition<BsonDocument> ForStep(BsonDocument marker, Guid execution, JobStepId step) =>
        _filter.Eq(Id, $"{marker[Journal].AsString}:{execution:N}:{step.Value:N}");

    static FilterDefinition<BsonDocument> ForWrite(FilterDefinition<BsonDocument> step, BsonDocument marker, BsonValue reservation) =>
        step & _filter.Eq(Reservation, reservation) & _filter.Lt(FencedThrough, marker[Epoch]);

    static JobStepDispatchRecord ToRecord(BsonDocument row) => new(
        new JobStepId(Guid.ParseExact(row[Step].AsString, "N")),
        row[Attempt].AsInt32,
        row[Confirmed].AsBoolean,
        ReadOutcome(row, Outcome),
        row[Result].IsBsonNull ? null : row[Result].AsString,
        row[Counted].AsBoolean,
        row[Stage].AsInt32,
        ReadOutcome(row, PreviousOutcome));

    static JobStepDispatchOutcome? ReadOutcome(BsonDocument row, string field) =>
        row[field].IsBsonNull ? null : (JobStepDispatchOutcome)row[field].AsInt32;

    static UpdateDefinition<BsonDocument> BuildDispatchUpdate(int attempt, int stage)
    {
        var newer = new BsonDocument("$lt", new BsonArray { $"${Attempt}", attempt });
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
        return _update.Pipeline(PipelineDefinition<BsonDocument, BsonDocument>.Create([changes, new BsonDocument("$unset", ReservationExpires)]));
    }

    async Task<BsonValue> ReserveStep(BsonDocument marker, Guid execution, JobStepId stepId, FilterDefinition<BsonDocument> step)
    {
        var fields = _update.SetOnInsert(Journal, marker[Journal])
            .SetOnInsert(Execution, execution.ToString("N"))
            .SetOnInsert(Step, stepId.Value.ToString("N"))
            .SetOnInsert(Reservation, Guid.NewGuid().ToString("N"))
            .SetOnInsert(ReservationExpires, DateTime.UtcNow.AddDays(1))
            .SetOnInsert(FencedThrough, 0L)
            .SetOnInsert(Attempt, 0);
        var options = new FindOneAndUpdateOptions<BsonDocument> { IsUpsert = true, ReturnDocument = ReturnDocument.After };
        var row = await Collection.FindOneAndUpdateAsync(step, fields, options).ConfigureAwait(false);
        return row[Reservation];
    }

    async Task<bool> UpdateCurrentStep(
        DispatchAttempt dispatch,
        FilterDefinition<BsonDocument> required,
        UpdateDefinition<BsonDocument> update)
    {
        var marker = await ReadActiveMarker(dispatch.JobId, dispatch.Execution).ConfigureAwait(false);
        if (marker is null)
        {
            return false;
        }

        var step = ForStep(marker, dispatch.Execution, dispatch.StepId);
        var row = await Collection.Find(step).Project<BsonDocument>(Builders<BsonDocument>.Projection.Include(Reservation))
            .FirstOrDefaultAsync().ConfigureAwait(false);
        if (row is null || !await MarkerIsStillActive(dispatch.JobId, marker).ConfigureAwait(false))
        {
            return false;
        }

        var current = ForWrite(step, marker, row[Reservation]) & _filter.Eq(Attempt, dispatch.Attempt) & required;
        return (await Collection.UpdateOneAsync(current, update).ConfigureAwait(false)).ModifiedCount == 1;
    }

    async Task<T> ReadForJob<T>(JobId jobId, T empty, Func<BsonDocument, Task<T>> read)
    {
        var marker = await ReadMarker(jobId).ConfigureAwait(false);
        return marker is null ? empty : await read(marker).ConfigureAwait(false);
    }

    async Task<Catch<T>> Execute<T>(string operation, Func<Task<T>> action)
    {
        try
        {
            await Collection.EnsureIndexesOnceAsync(
                _indexes,
                new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending(Journal).Ascending(Execution), new() { Name = "journal-execution" }),
                new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending(ReservationExpires), new() { Name = "expired-reservations", ExpireAfter = TimeSpan.Zero }))
                .ConfigureAwait(false);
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

    readonly record struct DispatchAttempt(JobId JobId, Guid Execution, JobStepId StepId, int Attempt);
}
