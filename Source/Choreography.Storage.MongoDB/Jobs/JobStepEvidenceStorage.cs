// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs;

/// <summary>
/// Represents an implementation of <see cref="IJobStepEvidenceStorage"/> for MongoDB, keeping one small document per planned step.
/// </summary>
/// <param name="database"><see cref="IMongoDatabase"/> for persistence.</param>
/// <param name="retry">The <see cref="TransientRetry"/> applied to storage operations.</param>
public class JobStepEvidenceStorage(IMongoDatabase database, TransientRetry retry) : IJobStepEvidenceStorage
{
    const string JobIdField = "jobId";
    const string ExecutionIdField = "executionId";
    const string JobStepIdField = "jobStepId";
    const string StageField = "stage";
    const string SucceededField = "succeeded";
    const int BatchSize = 1000;

    readonly ConcurrentDictionary<string, byte> _ensuredIndexes = new();

    IMongoCollection<BsonDocument> Collection => database.GetCollection<BsonDocument>(WellKnownCollectionNames.JobStepEvidence);

    /// <inheritdoc/>
    public async Task<Catch> RecordPlan(JobId jobId, Guid executionId, IReadOnlyCollection<(JobStepId Id, JobStepStage Stage)> steps)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            foreach (var batch in steps.Chunk(BatchSize))
            {
                var models = batch.Select(step => (WriteModel<BsonDocument>)new UpdateOneModel<BsonDocument>(
                    StepFilter(jobId, executionId, step.Id),
                    new BsonDocument("$setOnInsert", new BsonDocument { { StageField, step.Stage.Value }, { SucceededField, false } }))
                {
                    IsUpsert = true
                }).ToList();
                await retry.Execute($"recording the success evidence plan of job {jobId}", async () =>
                {
                    await Collection.BulkWriteAsync(models, new BulkWriteOptions { IsOrdered = false }).ConfigureAwait(false);
                    return true;
                }).ConfigureAwait(false);
            }
            return Catch.Success();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch> RecordSuccess(JobId jobId, Guid executionId, JobStepId jobStepId)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            await retry.Execute($"recording the success of step {jobStepId} of job {jobId}", async () =>
            {
                await Collection.UpdateOneAsync(
                    StepFilter(jobId, executionId, jobStepId),
                    new BsonDocument("$set", new BsonDocument(SucceededField, true))).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
            return Catch.Success();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<bool>> HasSucceeded(JobId jobId, Guid executionId, JobStepId jobStepId)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var filter = StepFilter(jobId, executionId, jobStepId) & Builders<BsonDocument>.Filter.Eq(SucceededField, true);
            return await retry.Execute(
                $"checking the success evidence of step {jobStepId} of job {jobId}",
                () => Collection.Find(filter).AnyAsync()).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<IReadOnlyList<JobStepEvidenceCount>>> Count(JobId jobId, Guid executionId)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var documents = await retry.Execute($"counting the success evidence of job {jobId}", async () =>
            {
                var pipeline = new[]
                {
                    new BsonDocument("$match", new BsonDocument
                    {
                        { JobIdField, new BsonBinaryData(jobId.Value, GuidRepresentation.Standard) },
                        { ExecutionIdField, new BsonBinaryData(executionId, GuidRepresentation.Standard) }
                    }),
                    new BsonDocument("$group", new BsonDocument
                    {
                        { "_id", "$" + StageField },
                        { "planned", new BsonDocument("$sum", 1) },
                        { "succeeded", new BsonDocument("$sum", new BsonDocument("$cond", new BsonArray { "$" + SucceededField, 1, 0 })) }
                    }),
                    new BsonDocument("$sort", new BsonDocument("_id", 1))
                };
                using var cursor = await Collection.AggregateAsync<BsonDocument>(pipeline).ConfigureAwait(false);
                return await cursor.ToListAsync().ConfigureAwait(false);
            }).ConfigureAwait(false);
            return Catch<IReadOnlyList<JobStepEvidenceCount>>.Success([.. documents.Select(document => new JobStepEvidenceCount(
                new JobStepStage(document["_id"].ToInt32()),
                document["planned"].ToInt32(),
                document["succeeded"].ToInt32()))]);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch> RemoveForExecution(JobId jobId, Guid executionId)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            await Collection.DeleteManyAsync(ExecutionFilter(jobId, executionId)).ConfigureAwait(false);
            return Catch.Success();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch> RemoveForJob(JobId jobId)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            await Collection.DeleteManyAsync(Builders<BsonDocument>.Filter.Eq(JobIdField, new BsonBinaryData(jobId.Value, GuidRepresentation.Standard))).ConfigureAwait(false);
            return Catch.Success();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static FilterDefinition<BsonDocument> ExecutionFilter(JobId jobId, Guid executionId) =>
        Builders<BsonDocument>.Filter.Eq(JobIdField, new BsonBinaryData(jobId.Value, GuidRepresentation.Standard)) &
        Builders<BsonDocument>.Filter.Eq(ExecutionIdField, new BsonBinaryData(executionId, GuidRepresentation.Standard));

    static FilterDefinition<BsonDocument> StepFilter(JobId jobId, Guid executionId, JobStepId jobStepId) =>
        ExecutionFilter(jobId, executionId) &
        Builders<BsonDocument>.Filter.Eq(JobStepIdField, new BsonBinaryData(jobStepId.Value, GuidRepresentation.Standard));

    async Task EnsureIndexes() =>
        await Collection.EnsureIndexesOnceAsync(
            _ensuredIndexes,
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending(JobIdField).Ascending(ExecutionIdField).Ascending(JobStepIdField),
                new CreateIndexOptions { Name = "jobId_executionId_jobStepId", Unique = true, Background = true })).ConfigureAwait(false);
}
