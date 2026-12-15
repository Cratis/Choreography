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
    /// <summary>
    /// The collection that tracks step writes by job ID.
    /// </summary>
    internal const string StepTransitionsCollectionName = "job-step-transitions";

    const string TransitionVersion = "version";
    const string TransitionsInFlight = "inFlight";

    readonly ConcurrentDictionary<string, byte> _ensuredIndexes = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="JobStepStorage"/> class with the default transient error retry.
    /// </summary>
    /// <param name="database"><see cref="IMongoDatabase"/> for persistence.</param>
    public JobStepStorage(IMongoDatabase database)
        : this(database, TransientRetry.Default)
    {
    }

    IMongoCollection<JobStepState> Collection => GetTypedCollection<JobStepState>();

    IMongoCollection<JobStepState> FailedCollection => GetTypedFailedCollection<JobStepState>();

    IMongoCollection<BsonDocument> StepTransitions => database.GetCollection<BsonDocument>(StepTransitionsCollectionName);

    /// <inheritdoc/>
    public Task<Catch> RemoveAllForJob(JobId jobId) => AttemptStepTransition(jobId, async () =>
    {
        await DeleteAllForJob(Collection, jobId).ConfigureAwait(false);
        await DeleteAllForJob(FailedCollection, jobId).ConfigureAwait(false);
    });

    /// <inheritdoc/>
    public Task<Catch> RemoveAllForJob(JobId jobId, Guid executionId) => AttemptStepTransition(jobId, async () =>
    {
        var filter = GetJobIdFilter<JobStepState>(jobId) & ExecutionStampFilter(executionId);
        await Collection.DeleteManyAsync(filter).ConfigureAwait(false);
        await FailedCollection.DeleteManyAsync(filter).ConfigureAwait(false);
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
    public Task<Catch> RemoveAllNonFailedForJob(JobId jobId) =>
        AttemptStepTransition(jobId, () => DeleteAllForJob(Collection, jobId));

    /// <inheritdoc/>
    public Task<Catch> Remove(JobId jobId, JobStepId jobStepId) => AttemptStepTransition(
        jobId,
        async () =>
        {
            await Collection.DeleteOneAsync(GetIdFilter<JobStepState>(jobId, jobStepId)).ConfigureAwait(false);
            await FailedCollection.DeleteOneAsync(GetIdFilter<JobStepState>(jobId, jobStepId)).ConfigureAwait(false);
        },
        ensureIndexes: false);

    /// <inheritdoc/>
    public Task<Catch<IImmutableList<JobStepState>>> GetForJob(JobId jobId, params JobStepStatus[] statuses) =>
        ReadSteps(jobId, null, statuses);

    /// <inheritdoc/>
    public Task<Catch<IImmutableList<JobStepState>>> GetForExecution(JobId jobId, Guid executionId, params JobStepStatus[] statuses) =>
        ReadSteps(jobId, executionId, statuses);

    /// <inheritdoc/>
    public Task<Catch<int>> CountForJob(JobId jobId, params JobStepStatus[] statuses) => CountSteps(jobId, null, statuses);

    /// <inheritdoc/>
    public Task<Catch<int>> CountForExecution(JobId jobId, Guid executionId) => CountSteps(jobId, executionId, []);

    /// <inheritdoc/>
    public async Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountByStatus(JobId jobId)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var filter = GetJobIdFilter<JobStepState>(jobId);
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

            await WithStepTransition(jobId, () => SaveStep(jobId, jobStepId, state)).ConfigureAwait(false);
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

            await WithStepTransition(jobId, async () =>
            {
                await SaveStep(jobId, jobStepId, jobStepState).ConfigureAwait(false);
                await GetTypedCollection<TJobStepState>().DeleteOneAsync(GetIdFilter<TJobStepState>(jobId, jobStepId)).ConfigureAwait(false);
            }).ConfigureAwait(false);
            return default(None);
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

    static Task<DeleteResult> DeleteAllForJob(IMongoCollection<JobStepState> collection, JobId jobId) =>
        collection.DeleteManyAsync(GetJobIdFilter<JobStepState>(jobId));

    static async Task<List<JobStepState>> ReadMatchingSteps(IMongoCollection<JobStepState> collection, FilterDefinition<JobStepState> filter)
    {
        using var cursor = await collection.FindAsync(filter).ConfigureAwait(false);
        return await cursor.ToListAsync().ConfigureAwait(false);
    }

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

    static FilterDefinition<JobStepState> StepFilter(JobId jobId, Guid? executionId, JobStepStatus[] statuses)
    {
        var filter = GetJobIdFilter<JobStepState>(jobId);
        if (executionId is { } id)
        {
            filter &= ExecutionStampFilter(id) | ExecutionStampFilter(null);
        }
        if (statuses.Length > 0)
        {
            filter &= Builders<JobStepState>.Filter.In(nameof(JobStepState.Status).ToCamelCase(), statuses);
        }
        return filter;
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

    static FilterDefinition<BsonDocument> StepTransitionFilter(JobId jobId) =>
        Builders<BsonDocument>.Filter.Eq("_id", new BsonBinaryData(jobId.Value, GuidRepresentation.Standard));

    static Task<UpdateResult> ChangeStepTransition(
        IMongoCollection<BsonDocument> transitions,
        FilterDefinition<BsonDocument> filter,
        int inFlightDelta) =>
        transitions.UpdateOneAsync(
            filter,
            Builders<BsonDocument>.Update.Inc(TransitionVersion, 1L).Inc(TransitionsInFlight, inFlightDelta),
            new UpdateOptions { IsUpsert = true });

    static async Task<(long Version, int InFlight)> ReadStepTransition(
        IMongoCollection<BsonDocument> transitions,
        FilterDefinition<BsonDocument> filter)
    {
        using var cursor = await transitions.FindAsync(filter).ConfigureAwait(false);
        var state = await cursor.FirstOrDefaultAsync().ConfigureAwait(false);
        return state is null ? default : (state[TransitionVersion].AsInt64, state[TransitionsInFlight].AsInt32);
    }

    static InvalidOperationException UncertainStepCount(JobId jobId) =>
        new($"Job {jobId} has an in-flight step transition or its steps changed during the read.");

    IMongoCollection<TJobStepState> GetTypedCollection<TJobStepState>() => GetStepCollection<TJobStepState>(WellKnownCollectionNames.JobSteps);

    IMongoCollection<TJobStepState> GetTypedFailedCollection<TJobStepState>() => GetStepCollection<TJobStepState>(WellKnownCollectionNames.FailedJobSteps);

    IMongoCollection<TJobStepState> GetStepCollection<TJobStepState>(string name)
    {
        var collection = database.GetCollection<TJobStepState>(name);

        // Do not close the transition until MongoDB acknowledges the step writes.
        return database.Settings is { WriteConcern.IsAcknowledged: false }
            ? collection.WithWriteConcern(WriteConcern.Acknowledged)
            : collection;
    }

    async Task SaveStep<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState state)
    {
        var actualState = (state as JobStepState)!;
        var failed = ShouldBeStoredInFailedCollection(actualState.Status);
        var collection = failed ? GetTypedFailedCollection<TJobStepState>() : GetTypedCollection<TJobStepState>();
        var filter = GetIdFilter<TJobStepState>(jobId, jobStepId);
        await retry.Execute(
            $"saving job step {jobStepId} of job {jobId}",
            () => collection.ReplaceOneAsync(filter, state, new ReplaceOptions { IsUpsert = true })).ConfigureAwait(false);

        // A step that runs again after it failed leaves the failed collection; only a step on a later attempt can be there.
        if (actualState.Attempt > 1 && !failed)
        {
            await retry.Execute(
                $"removing the failed record of job step {jobStepId} of job {jobId}",
                () => GetTypedFailedCollection<TJobStepState>().DeleteOneAsync(filter)).ConfigureAwait(false);
        }
    }

    async Task<Catch> AttemptStepTransition(JobId jobId, Func<Task> action, bool ensureIndexes = true)
    {
        try
        {
            if (ensureIndexes)
            {
                await EnsureIndexes().ConfigureAwait(false);
            }

            await WithStepTransition(jobId, action).ConfigureAwait(false);
            return Catch.Success();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    async Task WithStepTransition(JobId jobId, Func<Task> action)
    {
        var transitions = StepTransitions.WithWriteConcern(WriteConcern.WMajority);
        var filter = StepTransitionFilter(jobId);
        await ChangeStepTransition(transitions, filter, 1).ConfigureAwait(false);
        await action().ConfigureAwait(false);

        // Leave the marker open if a write was not confirmed: it could still finish on the server.
        await ChangeStepTransition(transitions, filter, -1).ConfigureAwait(false);
    }

    async Task EnsureIndexes()
    {
        var jobIdIndex = new CreateIndexModel<JobStepState>(
            Builders<JobStepState>.IndexKeys.Ascending("_id.jobId"),
            new CreateIndexOptions { Name = "jobId", Background = true });
        await Collection.EnsureIndexesOnceAsync(_ensuredIndexes, jobIdIndex).ConfigureAwait(false);
        await FailedCollection.EnsureIndexesOnceAsync(_ensuredIndexes, jobIdIndex).ConfigureAwait(false);
    }

    async Task<Catch<IImmutableList<JobStepState>>> ReadSteps(JobId jobId, Guid? executionId, JobStepStatus[] statuses)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var includeAll = ShouldIncludeAllJobSteps(statuses);
            var includeActive = includeAll || !statuses.All(ShouldBeStoredInFailedCollection);
            var includeFailed = includeAll || ShouldBeStoredInFailedCollection(statuses);
            var filter = StepFilter(jobId, executionId, statuses);

            return await retry.Execute<Catch<IImmutableList<JobStepState>>>($"getting job steps of job {jobId}", async () =>
            {
                if (!includeFailed)
                {
                    return (await ReadMatchingSteps(Collection, filter).ConfigureAwait(false)).ToImmutableList();
                }
                if (!includeActive)
                {
                    return (await ReadMatchingSteps(FailedCollection, filter).ConfigureAwait(false)).ToImmutableList();
                }
                if (executionId is not null)
                {
                    return await ReadExecutionStepsAcrossCollections(jobId, filter).ConfigureAwait(false);
                }

                var failed = await ReadMatchingSteps(FailedCollection, filter).ConfigureAwait(false);
                var active = await ReadMatchingSteps(Collection, filter).ConfigureAwait(false);
                return active.Concat(failed).ToImmutableList();
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    async Task<Catch<IImmutableList<JobStepState>>> ReadExecutionStepsAcrossCollections(JobId jobId, FilterDefinition<JobStepState> filter)
    {
        var transitions = StepTransitions.WithReadPreference(ReadPreference.Primary);
        var transitionFilter = StepTransitionFilter(jobId);
        var before = await ReadStepTransition(transitions, transitionFilter).ConfigureAwait(false);
        if (before.InFlight != 0)
        {
            return UncertainStepCount(jobId);
        }

        var activeCollection = Collection.WithReadPreference(ReadPreference.Primary);
        var active = await ReadMatchingSteps(activeCollection, filter).ConfigureAwait(false);
        var failed = await ReadMatchingSteps(FailedCollection.WithReadPreference(ReadPreference.Primary), filter).ConfigureAwait(false);
        var currentActive = await ReadMatchingSteps(activeCollection, filter).ConfigureAwait(false);

        var after = await ReadStepTransition(transitions, transitionFilter).ConfigureAwait(false);
        if (after != before)
        {
            return UncertainStepCount(jobId);
        }

        return currentActive.Concat(failed).Concat(active)
            .DistinctBy(step => (step.Id, step.ExecutionStamp)).ToImmutableList();
    }

    async Task<Catch<int>> CountSteps(JobId jobId, Guid? executionId, JobStepStatus[] statuses)
    {
        try
        {
            await EnsureIndexes().ConfigureAwait(false);
            var includeAll = ShouldIncludeAllJobSteps(statuses);
            var filter = StepFilter(jobId, executionId, statuses);
            var count = 0L;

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
}
