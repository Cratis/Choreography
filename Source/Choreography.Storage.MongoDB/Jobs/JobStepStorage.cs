// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Cratis.Strings;
using MongoDB.Bson;
using MongoDB.Driver;
using OneOf.Types;
using JobStepError = Cratis.Choreography.Storage.Jobs.JobStepError;

namespace Cratis.Choreography.Storage.MongoDB.Jobs;

/// <summary>
/// Represents an implementation of <see cref="IJobStorage"/> for MongoDB.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="JobStorage"/> class.
/// </remarks>
/// <param name="database"><see cref="IMongoDatabase"/> for persistence.</param>
/// <param name="retry">The <see cref="TransientRetry"/> applied to storage operations.</param>
public class JobStepStorage(IMongoDatabase database, TransientRetry retry) : IJobStepStorage
{
    const int StepDeleteBatchSize = 1000;

    readonly ConcurrentDictionary<string, byte> _ensuredIndexes = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="JobStepStorage"/> class with the default transient error retry.
    /// </summary>
    /// <param name="database"><see cref="IMongoDatabase"/> for persistence.</param>
    public JobStepStorage(IMongoDatabase database)
        : this(database, TransientRetry.Default)
    {
    }

    /// <summary>
    /// Gets the collection names for this storage partition.
    /// </summary>
    internal JobsCollectionNames Names { get; init; } = JobsCollectionNames.Default;

    IMongoCollection<JobStepState> Collection => database.GetCollection<JobStepState>(Names.JobSteps);

    IMongoCollection<JobStepState> FailedCollection => database.GetCollection<JobStepState>(Names.FailedJobSteps);

    /// <inheritdoc/>
    public Task<Catch> RemoveAllForJob(JobId jobId) => Attempt(async () =>
    {
        await EnsureIndexes().ConfigureAwait(false);
        await DeleteAllForJob(Collection, jobId).ConfigureAwait(false);
        await DeleteAllForJob(FailedCollection, jobId).ConfigureAwait(false);
    });

    /// <inheritdoc/>
    public Task<Catch> RemoveAllForJob(JobId jobId, Guid executionId) => RemoveForStamp(jobId, executionId);

    /// <inheritdoc/>
    public Task<Catch> RemoveUnstampedForJob(JobId jobId) => RemoveForStamp(jobId, null);

    /// <inheritdoc/>
    public Task<Catch> RemoveUnstampedForJob(JobId jobId, IReadOnlyCollection<JobStepId> stepIds) => Attempt(async () =>
    {
        await EnsureIndexes().ConfigureAwait(false);
        var unstamped = GetJobIdFilter<JobStepState>(jobId) & ExecutionStampFilter(null);
        var stepIdField = new StringFieldDefinition<JobStepState, BsonBinaryData>("_id.jobStepId");
        foreach (var ids in stepIds.Select(id => new BsonBinaryData(id.Value, GuidRepresentation.Standard)).Chunk(StepDeleteBatchSize))
        {
            await DeleteSteps(unstamped & Builders<JobStepState>.Filter.In(stepIdField, ids)).ConfigureAwait(false);
        }
    });

    /// <inheritdoc/>
    public async Task<Catch<IReadOnlyCollection<JobId>>> GetJobIdsWithSteps()
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var active = await ReadStepOwners(Collection).ConfigureAwait(false);
            var failed = await ReadStepOwners(FailedCollection).ConfigureAwait(false);
            return Catch.Success<IReadOnlyCollection<JobId>>([.. active.Concat(failed).Distinct()]);
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <inheritdoc/>
    public Task<Catch> RemoveAllNonFailedForJob(JobId jobId) => Attempt(async () =>
    {
        await EnsureIndexes().ConfigureAwait(false);
        await DeleteAllForJob(Collection, jobId).ConfigureAwait(false);
    });

    /// <inheritdoc/>
    public Task<Catch> Remove(JobId jobId, JobStepId jobStepId) => Attempt(async () =>
    {
        await Collection.DeleteOneAsync(GetIdFilter<JobStepState>(jobId, jobStepId)).ConfigureAwait(false);
        await FailedCollection.DeleteOneAsync(GetIdFilter<JobStepState>(jobId, jobStepId)).ConfigureAwait(false);
    });

    /// <inheritdoc/>
    public async Task<Catch<IImmutableList<JobStepState>>> GetForJob(JobId jobId, params JobStepStatus[] statuses)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var includeAll = ShouldIncludeAllJobSteps(statuses);
            var failedJobSteps = new List<JobStepState>();
            var jobSteps = new List<JobStepState>();
            var filter = GetJobIdFilter<JobStepState>(jobId);

            if (statuses.Length > 0)
            {
                filter &= Builders<JobStepState>.Filter.In(nameof(JobStepState.Status).ToCamelCase(), statuses);
            }

            return await retry.Execute($"getting job steps of job {jobId}", async () =>
            {
                if (ShouldBeStoredInFailedCollection(statuses) || includeAll)
                {
                    using var failedCursor = await FailedCollection.FindAsync(filter).ConfigureAwait(false);
                    failedJobSteps = await failedCursor.ToListAsync();
                }
                if (!statuses.All(ShouldBeStoredInFailedCollection) || includeAll)
                {
                    using var cursor = await Collection.FindAsync(filter).ConfigureAwait(false);
                    jobSteps = await cursor.ToListAsync();
                }

                return jobSteps.Concat(failedJobSteps).ToImmutableList();
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<IReadOnlyCollection<JobStepId>>> GetUnstampedStepIds(JobId jobId)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var filter = GetJobIdFilter<JobStepState>(jobId) & ExecutionStampFilter(null);
            var stepIds = await retry.Execute($"getting unstamped step IDs of job {jobId}", async () =>
            {
                var active = await ReadStepIds(Collection, filter).ConfigureAwait(false);
                var failed = await ReadStepIds(FailedCollection, filter).ConfigureAwait(false);
                return active.Concat(failed).ToArray();
            }).ConfigureAwait(false);
            return Catch.Success<IReadOnlyCollection<JobStepId>>(stepIds);
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<int>> CountForJob(JobId jobId, params JobStepStatus[] statuses)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var includeAll = ShouldIncludeAllJobSteps(statuses);
            var filter = GetJobIdFilter<JobStepState>(jobId);
            var count = 0L;

            if (statuses.Length > 0)
            {
                filter &= Builders<JobStepState>.Filter.In(nameof(JobStepState.Status).ToCamelCase(), statuses);
            }

            return await retry.Execute($"counting job steps of job {jobId}", async () =>
            {
                if (ShouldBeStoredInFailedCollection(statuses) || includeAll)
                {
                    count = await FailedCollection.CountDocumentsAsync(filter).ConfigureAwait(false);
                }
                if (!statuses.All(ShouldBeStoredInFailedCollection) || includeAll)
                {
                    count += await Collection.CountDocumentsAsync(filter).ConfigureAwait(false);
                }
                return (int)count;
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<int>> CountForRestart(JobId jobId, Guid? executionId)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var filter = GetJobIdFilter<JobStepState>(jobId);
            if (executionId is not null)
            {
                filter &= ExecutionStampFilter(executionId) | ExecutionStampFilter(null);
            }

            return await retry.Execute($"counting job steps of job {jobId}", async () =>
            {
                var failed = await FailedCollection.WithReadPreference(ReadPreference.Primary).CountDocumentsAsync(filter).ConfigureAwait(false);
                var active = await Collection.WithReadPreference(ReadPreference.Primary).CountDocumentsAsync(filter).ConfigureAwait(false);
                return checked((int)(failed + active));
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountByStatus(JobId jobId) => CountByStatusCore(jobId, null);

    /// <inheritdoc/>
    public Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountByStatus(JobId jobId, Guid? executionId) =>
        executionId is null ? CountByStatus(jobId) : CountByStatusCore(jobId, executionId);

    /// <inheritdoc/>
    public Catch<IObservable<IEnumerable<JobStepState>>> ObserveForJob(JobId jobId)
    {
        try
        {
            throw new NotImplementedException();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<TJobStepState, JobStepError>> Read<TJobStepState>(JobId jobId, JobStepId jobStepId)
    {
        try
        {
            if (JobStepStateType.Verify(typeof(TJobStepState)).TryGetError(out var error))
            {
                return error;
            }

            var filter = GetIdFilter<TJobStepState>(jobId, jobStepId);
            var state = await retry.Execute($"reading job step {jobStepId} of job {jobId}", async () =>
            {
                using var cursor = await GetTypedCollection<TJobStepState>().FindAsync(filter).ConfigureAwait(false);
                var found = await cursor.FirstOrDefaultAsync();
                if (found is not null)
                {
                    return found;
                }

                // A step that failed lives in the failed collection; it must be readable to run again.
                using var failedCursor = await GetTypedFailedCollection<TJobStepState>().FindAsync(filter).ConfigureAwait(false);
                return await failedCursor.FirstOrDefaultAsync();
            }).ConfigureAwait(false);
            return state is not null ? state : JobStepError.NotFound;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<None, JobStepError>> Save<TJobStepState>(
        JobId jobId,
        JobStepId jobStepId,
        TJobStepState state)
    {
        try
        {
            if (JobStepStateType.Verify(typeof(TJobStepState)).TryGetError(out var error))
            {
                return error;
            }

            var actualState = (state as JobStepState)!;
            var collection = ShouldBeStoredInFailedCollection(actualState.Status)
                ? GetTypedFailedCollection<TJobStepState>()
                : GetTypedCollection<TJobStepState>();
            await retry.Execute(
                $"saving job step {jobStepId} of job {jobId}",
                () => collection.ReplaceOneAsync(GetIdFilter<TJobStepState>(jobId, jobStepId), state, new ReplaceOptions { IsUpsert = true })).ConfigureAwait(false);

            // A step that runs again after it failed leaves the failed collection; only a step on a later attempt can be there.
            if (actualState.Attempt > 1 && !ShouldBeStoredInFailedCollection(actualState.Status))
            {
                await retry.Execute(
                    $"removing the failed record of job step {jobStepId} of job {jobId}",
                    () => GetTypedFailedCollection<TJobStepState>().DeleteOneAsync(GetIdFilter<TJobStepState>(jobId, jobStepId))).ConfigureAwait(false);
            }
            return default(None);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<None, JobStepError>> MoveToFailed<TJobStepState>(
        JobId jobId,
        JobStepId jobStepId,
        TJobStepState jobStepState)
    {
        try
        {
            if (JobStepStateType.Verify(typeof(TJobStepState)).TryGetError(out var error))
            {
                return error;
            }

            var saveResult = await Save(jobId, jobStepId, jobStepState);
            if (!saveResult.IsSuccess)
            {
                return saveResult;
            }

            await GetTypedCollection<TJobStepState>().DeleteOneAsync(GetIdFilter<TJobStepState>(jobId, jobStepId)).ConfigureAwait(false);
            return default(None);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static async Task<Catch> Attempt(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
            return Catch.Success();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static async Task<IEnumerable<JobId>> ReadStepOwners(IMongoCollection<JobStepState> collection)
    {
        using var owners = await collection.DistinctAsync(new StringFieldDefinition<JobStepState, Guid>("_id.jobId"), Builders<JobStepState>.Filter.Empty).ConfigureAwait(false);
        return (await owners.ToListAsync().ConfigureAwait(false)).Select(id => (JobId)id);
    }

    static async Task<IEnumerable<JobStepId>> ReadStepIds(IMongoCollection<JobStepState> collection, FilterDefinition<JobStepState> filter)
    {
        var documents = await collection.Find(filter)
            .Project(Builders<JobStepState>.Projection.Include("_id.jobStepId"))
            .ToListAsync().ConfigureAwait(false);
        return documents.Select(document => (JobStepId)document["_id"]["jobStepId"].AsBsonBinaryData.ToGuid(GuidRepresentation.Standard));
    }

    static Task<DeleteResult> DeleteAllForJob(IMongoCollection<JobStepState> collection, JobId jobId) =>
        collection.DeleteManyAsync(GetJobIdFilter<JobStepState>(jobId));

    static async Task AddCounts(
        IMongoCollection<JobStepState> collection,
        FilterDefinition<JobStepState> filter,
        string statusField,
        Dictionary<JobStepStatus, int> counts)
    {
        var groups = await collection.Aggregate()
            .Match(filter)
            .Group(new BsonDocument { { "_id", $"${statusField}" }, { "count", new BsonDocument("$sum", 1) } })
            .ToListAsync().ConfigureAwait(false);
        foreach (var group in groups)
        {
            var status = (JobStepStatus)group["_id"].ToInt32();
            counts[status] = counts.GetValueOrDefault(status) + group["count"].ToInt32();
        }
    }

    static FilterDefinition<JobStepState> ExecutionStampFilter(Guid? executionId) => Builders<JobStepState>.Filter.Eq(
        new StringFieldDefinition<JobStepState, Guid?>(nameof(JobStepState.ExecutionStamp).ToCamelCase()), executionId);

    static FilterDefinition<TDocument> GetJobIdFilter<TDocument>(Guid jobId, string prefix = "") =>
        Builders<TDocument>.Filter.Eq(
            new StringFieldDefinition<TDocument, BsonBinaryData>($"{prefix}_id.jobId"),
            new(jobId, GuidRepresentation.Standard));

    static FilterDefinition<TDocument> GetIdFilter<TDocument>(Guid jobId, Guid jobStepId) =>
        Builders<TDocument>.Filter.Eq(
            new StringFieldDefinition<TDocument, BsonDocument>("_id"),
            new()
            {
                {
                    "jobId",
                    new BsonBinaryData(jobId, GuidRepresentation.Standard)
                },
                {
                    "jobStepId", new BsonBinaryData(jobStepId, GuidRepresentation.Standard)
                }
            });

    static bool ShouldBeStoredInFailedCollection(JobStepStatus[] statuses) => statuses.Any(status => status is JobStepStatus.Failed or JobStepStatus.CompletedWithFailure);

    static bool ShouldBeStoredInFailedCollection(JobStepStatus status) => status is JobStepStatus.Failed or JobStepStatus.CompletedWithFailure;

    static bool ShouldIncludeAllJobSteps(JobStepStatus[] statuses) => statuses.Length == 0;

    async Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountByStatusCore(JobId jobId, Guid? executionId)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var filter = GetJobIdFilter<JobStepState>(jobId);
            if (executionId is not null)
            {
                filter &= ExecutionStampFilter(executionId) | ExecutionStampFilter(null);
            }

            var statusField = nameof(JobStepState.Status).ToCamelCase();

            var counted = await retry.Execute($"counting job steps of job {jobId} by status", async () =>
            {
                var counts = new Dictionary<JobStepStatus, int>();
                await AddCounts(Collection, filter, statusField, counts).ConfigureAwait(false);
                await AddCounts(FailedCollection, filter, statusField, counts).ConfigureAwait(false);
                return (IReadOnlyDictionary<JobStepStatus, int>)counts;
            }).ConfigureAwait(false);
            return Catch<IReadOnlyDictionary<JobStepStatus, int>>.Success(counted);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    Task<Catch> RemoveForStamp(JobId jobId, Guid? executionId) => Attempt(async () =>
    {
        await EnsureIndexes().ConfigureAwait(false);
        await DeleteSteps(GetJobIdFilter<JobStepState>(jobId) & ExecutionStampFilter(executionId)).ConfigureAwait(false);
    });

    async Task DeleteSteps(FilterDefinition<JobStepState> filter)
    {
        await Collection.DeleteManyAsync(filter).ConfigureAwait(false);
        await FailedCollection.DeleteManyAsync(filter).ConfigureAwait(false);
    }

    IMongoCollection<TJobStepState> GetTypedCollection<TJobStepState>() => database.GetCollection<TJobStepState>(Names.JobSteps);

    IMongoCollection<TJobStepState> GetTypedFailedCollection<TJobStepState>() => database.GetCollection<TJobStepState>(Names.FailedJobSteps);

    async Task EnsureIndexes()
    {
        var jobIdIndex = new CreateIndexModel<JobStepState>(
            Builders<JobStepState>.IndexKeys.Ascending("_id.jobId"),
            new CreateIndexOptions { Name = "jobId", Background = true });
        await Collection.EnsureIndexesOnceAsync(_ensuredIndexes, jobIdIndex).ConfigureAwait(false);
        await FailedCollection.EnsureIndexesOnceAsync(_ensuredIndexes, jobIdIndex).ConfigureAwait(false);
    }
}
