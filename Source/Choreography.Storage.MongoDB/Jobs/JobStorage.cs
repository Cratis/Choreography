// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using MongoDB.Driver.Core.Servers;
using OneOf.Types;
using JobError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Storage.MongoDB.Jobs;

/// <summary>
/// Represents an implementation of <see cref="IJobStorage"/> for MongoDB.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="JobStorage"/> class.
/// </remarks>
/// <param name="database"><see cref="IMongoDatabase"/> for persistence.</param>
/// <param name="jobTypes"><see cref="IJobTypes"/> that knows about <see cref="JobType"/>.</param>
public class JobStorage(IMongoDatabase database, IJobTypes jobTypes) : IJobStorage, IJobWindowStorage
{
    const string StatusElementName = "status";
    const string TypeElementName = "type";
    const string CreatedElementName = "created";
    const string ExecutionIdElementName = "executionId";
    const string StopFinalizedElementName = "stopFinalized";
    static readonly JobStatus[] _terminalStatuses = [JobStatus.CompletedSuccessfully, JobStatus.CompletedWithFailures, JobStatus.Failed];
    static readonly TimeSpan _absenceCheckTimeout = TimeSpan.FromSeconds(5);
    readonly ConcurrentDictionary<string, byte> _ensuredIndexes = new();
    readonly ILogger<JobStorage> _logger = NullLogger<JobStorage>.Instance;
    readonly TransientRetry _retry = TransientRetry.Default;

    /// <summary>
    /// Initializes a new instance of the <see cref="JobStorage"/> class with logging.
    /// </summary>
    /// <param name="database">The database for persistence.</param>
    /// <param name="jobTypes">The registered job types.</param>
    /// <param name="logger">The logger.</param>
    public JobStorage(IMongoDatabase database, IJobTypes jobTypes, ILogger<JobStorage> logger)
        : this(database, jobTypes) => _logger = logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="JobStorage"/> class with logging and transient error retry.
    /// </summary>
    /// <param name="database">The database for persistence.</param>
    /// <param name="jobTypes">The registered job types.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="retry">The <see cref="TransientRetry"/> applied to storage operations.</param>
    public JobStorage(IMongoDatabase database, IJobTypes jobTypes, ILogger<JobStorage> logger, TransientRetry retry)
        : this(database, jobTypes, logger) => _retry = retry;

    /// <inheritdoc/>
    public JobWindowCapabilities Capabilities => JobWindowCapabilities.OrderedSummaries | JobWindowCapabilities.ConditionalFail |
        JobWindowCapabilities.FencedRemoval | JobWindowCapabilities.ReasonCode;

    /// <summary>
    /// Gets the indexes maintained on the jobs collection.
    /// </summary>
    /// <remarks>
    /// Keys are declared by stored BSON element name rather than by property expression: <see cref="JobState"/>
    /// is persisted through a custom, non-document serializer that the MongoDB LINQ provider cannot introspect,
    /// so an expression key over an enum member (Status/Type) throws ExpressionNotSupportedException when the
    /// index is rendered against the server's serializer registry.
    /// </remarks>
    internal static IReadOnlyList<CreateIndexModel<JobState>> Indexes { get; } =
    [
        new(
            Builders<JobState>.IndexKeys.Ascending(new StringFieldDefinition<JobState>(StatusElementName)),
            new CreateIndexOptions { Name = "status", Background = true }),
        new(
            Builders<JobState>.IndexKeys
                .Ascending(new StringFieldDefinition<JobState>(TypeElementName))
                .Ascending(new StringFieldDefinition<JobState>(StatusElementName)),
            new CreateIndexOptions { Name = "type_status", Background = true }),
        new(
            Builders<JobState>.IndexKeys
                .Ascending(new StringFieldDefinition<JobState>(StatusElementName))
                .Ascending(new StringFieldDefinition<JobState>(CreatedElementName))
                .Ascending("_id"),
            new CreateIndexOptions { Name = "status_created", Background = true }),
        new(
            Builders<JobState>.IndexKeys
                .Ascending(new StringFieldDefinition<JobState>(TypeElementName))
                .Ascending(new StringFieldDefinition<JobState>(StatusElementName))
                .Ascending(new StringFieldDefinition<JobState>(CreatedElementName))
                .Ascending("_id"),
            new CreateIndexOptions { Name = "type_status_created", Background = true }),
        new(
            Builders<JobState>.IndexKeys
                .Ascending(new StringFieldDefinition<JobState>(StatusElementName))
                .Ascending(new StringFieldDefinition<JobState>(StopFinalizedElementName)),
            new CreateIndexOptions { Name = "status_stopFinalized", Background = true })
    ];

    /// <summary>
    /// Gets the collection names for this storage partition.
    /// </summary>
    internal JobsCollectionNames Names { get; init; } = JobsCollectionNames.Default;

    IMongoCollection<JobState> Collection => database.GetCollection<JobState>(Names.Jobs);

    /// <inheritdoc/>
    public async Task<Catch<JobState, JobError>> GetJob(JobId jobId)
    {
        try
        {
            var job = await _retry.Execute($"getting job {jobId}", async () =>
            {
                // Orphan cleanup relies on this read to establish which execution owns the steps.
                using var cursor = await Collection.WithReadPreference(ReadPreference.Primary)
                    .FindAsync(GetIdFilter<JobState>(jobId)).ConfigureAwait(false);
                return await cursor.SingleOrDefaultAsync();
            }).ConfigureAwait(false);
#pragma warning disable RCS1084 // This is more clear
            return job is not null ? job : JobError.NotFound;
#pragma warning restore RCS1084
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<bool>> IsGone(JobId jobId)
    {
        try
        {
            // A former primary that has not noticed its demotion, or a majority read, can miss a job that was just saved.
            // A linearizable read cannot, but a standalone server does not support it and has no other member to lag behind.
            // The type of the server decides, because the driver calls every direct connection a standalone cluster.
            var concern = database.Client.Cluster.Description.Servers is [{ Type: ServerType.Standalone }] ? ReadConcern.Local : ReadConcern.Linearizable;
            using var cursor = await Collection.WithReadPreference(ReadPreference.Primary).WithReadConcern(concern)
                .FindAsync(GetIdFilter<JobState>(jobId), new FindOptions<JobState, BsonDocument>
                {
                    Projection = Builders<JobState>.Projection.Include("_id"),
                    Limit = 1,
                    MaxTime = _absenceCheckTimeout
                }).ConfigureAwait(false);
            return await cursor.SingleOrDefaultAsync().ConfigureAwait(false) is null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<JobType, JobError>> GetJobType(JobId jobId)
    {
        try
        {
            var document = await _retry.Execute($"getting type of job {jobId}", async () =>
            {
                using var cursor = await Collection.FindAsync(GetIdFilter<JobState>(jobId), new FindOptions<JobState, BsonDocument>
                {
                    Projection = Builders<JobState>.Projection.Include(TypeElementName).Exclude("_id"),
                    Limit = 1
                }).ConfigureAwait(false);
                return await cursor.SingleOrDefaultAsync();
            }).ConfigureAwait(false);
            return document is not null ? new JobType(document[TypeElementName].AsString) : JobError.NotFound;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<IImmutableList<JobState>>> GetJobs(params JobStatus[] statuses)
    {
        try
        {
            var jobs = await _retry.Execute("getting jobs", () => GetJobsRaw(statuses)).ConfigureAwait(false);
            return jobs.ToImmutableList();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<IImmutableList<JobState>>> GetJobsExcludingFinalizedStops(params JobStatus[] statuses)
    {
        try
        {
            var jobs = await _retry.Execute(
                "getting jobs excluding finalized stops",
                () => GetJobsRaw(ExcludingFinalizedStopsFilter<JobState>(statuses), 0, 0)).ConfigureAwait(false);
            return jobs.ToImmutableList();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<IImmutableList<JobState>>> GetJobs(JobQuery query)
    {
        try
        {
            var jobs = await _retry.Execute("getting a page of jobs", () => GetJobsRaw(query)).ConfigureAwait(false);
            return jobs.ToImmutableList();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public Catch<ISubject<IEnumerable<JobState>>> ObserveJobs(params JobStatus[] statuses)
    {
        try
        {
            if (jobTypes is IJobTypesCatalog catalog)
            {
                // Narrow at the server, before the observer applies paging, counts results or tracks membership.
                var registeredTypes = Builders<JobState>.Filter.In(
                    new StringFieldDefinition<JobState, string>(TypeElementName),
                    catalog.All.Select(type => type.Value));
                return Catch.Success(Collection.Observe(registeredTypes & StatusFilter<JobState>(statuses)));
            }

            // Legacy registries cannot supply a server-side type filter. Observe raw requests and skip unknown
            // types before deserializing them. Paging/counts in this fallback still describe the stored rows.
            var source = GetTypedCollection<StoredJob>().Observe(StatusFilter<StoredJob>(statuses));
            return Catch.Success(Subject.Create<IEnumerable<JobState>>(
                Observer.Create<IEnumerable<JobState>>(
                    jobs => source.OnNext(jobs.Select(job => BsonSerializer.Deserialize<StoredJob>(job.ToBsonDocument()))),
                    source.OnError,
                    source.OnCompleted),
                source.Select(documents => (IEnumerable<JobState>)DeserializeJobs<JobState>(documents.Select(document => document.ToBsonDocument())))));
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch> Remove(JobId jobId)
    {
        try
        {
            await _retry.Execute($"removing job {jobId}", () => Collection.DeleteOneAsync(GetIdFilter<JobState>(jobId))).ConfigureAwait(false);
            return Catch.Success();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public Task<Catch<bool>> RemoveTerminal(JobId jobId) =>
        RemoveTerminal(jobId, StatusFilter<JobState>(_terminalStatuses));

    /// <inheritdoc/>
    public Task<Catch<bool>> RemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore) =>
        RemoveTerminal(jobId, TerminalFilter(createdBefore) & ExecutionFilter<JobState>(expectedExecutionId));

    /// <inheritdoc/>
    public Task<Catch<bool>> RemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore, int expectedStatusChanges) =>
        expectedStatusChanges < 0
            ? Task.FromResult(Catch.Success(false))
            : RemoveTerminal(jobId, TerminalFilter(createdBefore) & ExecutionFilter<JobState>(expectedExecutionId) & StatusHistorySizeFilter(expectedStatusChanges));

    /// <inheritdoc/>
    public Task<Catch<bool>> TryReopenFailed<TJobState>(JobId jobId, Guid? expectedExecutionId, TJobState reopened) =>
        TryReopen(jobId, expectedExecutionId, JobStatus.Failed, reopened);

    /// <inheritdoc/>
    public async Task<Catch<bool>> TryReopen<TJobState>(JobId jobId, Guid? expectedExecutionId, JobStatus expectedStatus, TJobState reopened)
    {
        try
        {
            var filter = GetIdFilter<TJobState>(jobId) & StatusFilter<TJobState>([expectedStatus]) & ExecutionFilter<TJobState>(expectedExecutionId);

            // Use the driver's retryable write, not an application retry which could report a miss after an acknowledged-lost hit.
            var replaced = await GetTypedCollection<TJobState>().ReplaceOneAsync(filter, reopened, new ReplaceOptions { IsUpsert = false }).ConfigureAwait(false);
            return replaced.MatchedCount == 1;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<TJobState, JobError>> Read<TJobState>(JobId jobId)
    {
        try
        {
            if (JobStateType.Verify(typeof(TJobState)).TryGetError(out var error))
            {
                return error;
            }

            var jobState = await _retry.Execute($"reading job {jobId}", async () =>
            {
                using var cursor = await GetTypedCollection<TJobState>().FindAsync(GetIdFilter<TJobState>(jobId)).ConfigureAwait(false);
                return await cursor.FirstOrDefaultAsync();
            }).ConfigureAwait(false);
            return jobState is not null ? jobState : JobError.NotFound;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<None, JobError>> Save<TJobState>(JobId jobId, TJobState state)
    {
        try
        {
            if (JobStateType.Verify(typeof(TJobState)).TryGetError(out var error))
            {
                return error;
            }

            await _retry.Execute(
                $"saving job {jobId}",
                () => GetTypedCollection<TJobState>().ReplaceOneAsync(GetIdFilter<TJobState>(jobId), state, new ReplaceOptions { IsUpsert = true })).ConfigureAwait(false);

            return default(None);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<IImmutableList<TJobState>, JobError>> GetJobs<TJobType, TJobState>(params JobStatus[] statuses)
    {
        try
        {
            if (JobStateType.Verify(typeof(TJobState)).TryGetError(out var error))
            {
                return error;
            }
            if (jobTypes.GetFor(typeof(TJobType)).TryPickT1(out _, out var jobType))
            {
                return JobError.TypeIsNotAssociatedWithAJobType;
            }

            var jobs = await _retry.Execute("getting jobs of type", async () =>
            {
                await EnsureIndexes().ConfigureAwait(false);
                using var cursor = await GetTypedCollection<TJobState>().FindAsync(
                    TypeAndStatusFilter<TJobState>(jobType, statuses),
                    new FindOptions<TJobState, BsonDocument>()).ConfigureAwait(false);
                return await DeserializeJobs<TJobState>(cursor).ConfigureAwait(false);
            }).ConfigureAwait(false);
            return jobs.ToImmutableList();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<bool>> RecordCountedOutcome<TJobState>(JobId jobId, JobStepId stepId, TJobState state)
        where TJobState : JobState
    {
        try
        {
            var members = BsonClassMap.LookupClassMap(state.GetType());
            var counted = members.AllMemberMaps.Single(map => map.MemberName == nameof(JobState.CompletedStepsCounted)).ElementName;
            var progress = members.AllMemberMaps.Single(map => map.MemberName == nameof(JobState.Progress)).ElementName;
            var update = Builders<JobState>.Update.AddToSet(counted, stepId).Set(progress, state.Progress);
            var updated = await _retry.Execute(
                $"recording a counted outcome for job {jobId}",
                () => Collection.UpdateOneAsync(GetIdFilter<JobState>(jobId), update)).ConfigureAwait(false);
            return updated.MatchedCount == 1;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <summary>
    /// Gets the filter matching jobs in any of the given statuses, or every job when no status is given.
    /// </summary>
    /// <param name="statuses">The <see cref="JobStatus">statuses</see> to match.</param>
    /// <typeparam name="TDocument">The job state document type the filter is built for.</typeparam>
    /// <returns>The <see cref="FilterDefinition{TDocument}"/> to query with.</returns>
    /// <remarks>
    /// Fields are named by stored BSON element name rather than by property expression, for the same reason the
    /// indexes are: <see cref="JobState"/> is persisted through a custom, non-document serializer the MongoDB LINQ
    /// provider cannot introspect, so an expression over an enum member throws ExpressionNotSupportedException when
    /// the filter is rendered against the server's serializer registry.
    /// </remarks>
    internal static FilterDefinition<TDocument> StatusFilter<TDocument>(IReadOnlyCollection<JobStatus> statuses) =>
        statuses.Count == 0
            ? Builders<TDocument>.Filter.Empty
            : Builders<TDocument>.Filter.Or(statuses.Select(status =>
                Builders<TDocument>.Filter.Eq(new StringFieldDefinition<TDocument, JobStatus>(StatusElementName), status)));

    /// <summary>
    /// Gets the filter matching jobs in any of the given statuses, or every job when no status is given, leaving out
    /// stopped jobs whose stop has been finalized.
    /// </summary>
    /// <param name="statuses">The <see cref="JobStatus">statuses</see> to match.</param>
    /// <typeparam name="TDocument">The job state document type the filter is built for.</typeparam>
    /// <returns>The <see cref="FilterDefinition{TDocument}"/> to query with.</returns>
    /// <remarks>
    /// A job stored before finalization existed has no <c lang="csharp">stopFinalized</c> element, and <c lang="csharp">$ne: true</c> keeps it.
    /// The stopped branch is kept separate so the <c lang="csharp">status_stopFinalized</c> index can bound it. Named by stored BSON
    /// element name for the reason given on <see cref="StatusFilter{TDocument}"/>.
    /// </remarks>
    internal static FilterDefinition<TDocument> ExcludingFinalizedStopsFilter<TDocument>(IReadOnlyCollection<JobStatus> statuses)
    {
        var status = new StringFieldDefinition<TDocument, JobStatus>(StatusElementName);
        var stopFinalized = new StringFieldDefinition<TDocument, bool>(StopFinalizedElementName);
        var filter = Builders<TDocument>.Filter;
        if (statuses.Count == 0)
        {
            return filter.Ne(status, JobStatus.Stopped) | filter.Ne(stopFinalized, true);
        }

        var otherStatuses = statuses.Where(candidate => candidate != JobStatus.Stopped).ToList();
        if (otherStatuses.Count == statuses.Count)
        {
            return StatusFilter<TDocument>(statuses);
        }

        var pendingStops = filter.Eq(status, JobStatus.Stopped) & filter.Ne(stopFinalized, true);
        return otherStatuses.Count == 0 ? pendingStops : StatusFilter<TDocument>(otherStatuses) | pendingStops;
    }

    /// <summary>
    /// Gets the filter matching jobs of a given type, narrowed to any of the given statuses when statuses are given.
    /// </summary>
    /// <param name="jobType">The <see cref="JobType"/> to match.</param>
    /// <param name="statuses">The <see cref="JobStatus">statuses</see> to narrow to.</param>
    /// <typeparam name="TDocument">The job state document type the filter is built for.</typeparam>
    /// <returns>The <see cref="FilterDefinition{TDocument}"/> to query with.</returns>
    /// <remarks>
    /// Named by stored BSON element name for the reason given on <see cref="StatusFilter{TDocument}"/>.
    /// </remarks>
    internal static FilterDefinition<TDocument> TypeAndStatusFilter<TDocument>(JobType jobType, IReadOnlyCollection<JobStatus> statuses)
    {
        var jobTypeFilter = Builders<TDocument>.Filter.Eq(new StringFieldDefinition<TDocument, JobType>(TypeElementName), jobType);
        return statuses.Count == 0
            ? jobTypeFilter
            : Builders<TDocument>.Filter.And(jobTypeFilter, StatusFilter<TDocument>(statuses));
    }

    static FilterDefinition<TDocument> GetIdFilter<TDocument>(Guid id) => Builders<TDocument>.Filter.Eq(new StringFieldDefinition<TDocument, Guid>("_id"), id);

    static FilterDefinition<TDocument> ExecutionFilter<TDocument>(Guid? executionId) => Builders<TDocument>.Filter.Eq(
        new StringFieldDefinition<TDocument, Guid?>(ExecutionIdElementName), executionId);

    static FilterDefinition<TDocument> QueryFilter<TDocument>(JobQuery query)
    {
        var filter = StatusFilter<TDocument>(query.Statuses);
        if (query.Type is { } type)
        {
            filter &= Builders<TDocument>.Filter.Eq(new StringFieldDefinition<TDocument, JobType>(TypeElementName), type);
        }
        if (query.CreatedBefore is { } createdBefore)
        {
            filter &= Builders<TDocument>.Filter.Lt(new StringFieldDefinition<TDocument, DateTimeOffset>(CreatedElementName), createdBefore);
        }
        return filter;
    }

    FilterDefinition<JobState> TerminalFilter(DateTimeOffset? createdBefore) =>
        QueryFilter<JobState>(new JobQuery
        {
            Statuses = _terminalStatuses,
            CreatedBefore = createdBefore
        });

    async Task<Catch<bool>> RemoveTerminal(JobId jobId, FilterDefinition<JobState> terminal)
    {
        try
        {
            // Use the driver's retryable write, not an application retry which could report a miss after an acknowledged-lost hit.
            var deleted = await Collection.DeleteOneAsync(GetIdFilter<JobState>(jobId) & terminal).ConfigureAwait(false);
            return deleted.DeletedCount == 1;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    IMongoCollection<TJobState> GetTypedCollection<TJobState>() => database.GetCollection<TJobState>(Names.Jobs);

    async Task EnsureIndexes() => await Collection.EnsureIndexesOnceAsync(_ensuredIndexes, [.. Indexes]).ConfigureAwait(false);

    async Task<List<JobState>> GetJobsRaw(params JobStatus[] statuses) => await GetJobsRaw(new JobQuery
    {
        Statuses = statuses,
        Take = 0
    }).ConfigureAwait(false);

    async Task<List<JobState>> GetJobsRaw(JobQuery query) => await GetJobsRaw(QueryFilter<JobState>(query), query.Skip, query.Take).ConfigureAwait(false);

    async Task<List<JobState>> GetJobsRaw(FilterDefinition<JobState> filter, int skip, int take)
    {
        await EnsureIndexes().ConfigureAwait(false);

        // The materialized Status field is kept in lockstep with the last status change (see the Job grain), so
        // filtering it directly is behavior-identical to the previous $arrayElemAt on statusChanges — and indexable.
        using var cursor = await Collection.FindAsync(
            filter,
            new FindOptions<JobState, BsonDocument>
            {
                Sort = Builders<JobState>.Sort.Ascending(CreatedElementName).Ascending("_id"),
                Skip = Math.Max(0, skip),
                Limit = take > 0 ? take : null
            }).ConfigureAwait(false);
        return await DeserializeJobs<JobState>(cursor).ConfigureAwait(false);
    }

    async Task<List<TJobState>> DeserializeJobs<TJobState>(IAsyncCursor<BsonDocument> cursor)
    {
        var jobs = new List<TJobState>();
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            jobs.AddRange(DeserializeJobs<TJobState>(cursor.Current));
        }
        return jobs;
    }

    List<TJobState> DeserializeJobs<TJobState>(IEnumerable<BsonDocument> documents)
    {
        var jobs = new List<TJobState>();
        foreach (var document in documents)
        {
            var jobType = new JobType(document[TypeElementName].AsString);
            if (!jobTypes.GetClrTypeFor(jobType).IsSuccess)
            {
                _logger.SkippingUnknownJobType(document["_id"].ToString()!, jobType);
                continue;
            }

            // Deserialize only registered types, so an obsolete request cannot abort the entire snapshot.
            jobs.Add(BsonSerializer.Deserialize<TJobState>(document));
        }
        return jobs;
    }

#pragma warning disable SA1202 // Keep these additions at the end to avoid conflicts with concurrent changes.
    /// <inheritdoc/>
    public Task<Catch<IImmutableList<JobSummary>>> GetSummaries(JobQuery query) => query.Take > 0
        ? GetJobSummaries(query)
        : Task.FromResult(Catch.Success<IImmutableList<JobSummary>>([]));

    /// <inheritdoc/>
    public Task<Catch<bool>> TryFail(JobId jobId, Guid? expectedExecutionId, JobStatus[] expectedStatuses, int expectedStatusChanges, JobStatusChanged change) =>
        TryFailJob(jobId, expectedExecutionId, expectedStatuses, expectedStatusChanges, change);

    /// <inheritdoc/>
    public Task<Catch<bool>> TryRemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore, int expectedStatusChanges) =>
        RemoveTerminal(jobId, expectedExecutionId, createdBefore, expectedStatusChanges);

    /// <inheritdoc/>
    public async Task<Catch<IImmutableList<JobSummary>>> GetJobSummaries(JobQuery query)
    {
        try
        {
            var page = await _retry.Execute<IImmutableList<JobSummary>>("getting a page of job summaries", async () =>
            {
                await EnsureIndexes().ConfigureAwait(false);
                using var cursor = await Collection.FindAsync(
                    QueryFilter<JobState>(query) & SummaryCursorFilter(query),
                    new FindOptions<JobState, BsonDocument>
                    {
                        Sort = query.NewestFirst
                            ? Builders<JobState>.Sort.Descending(CreatedElementName).Descending("_id")
                            : Builders<JobState>.Sort.Ascending(CreatedElementName).Ascending("_id"),
                        Limit = query.Take > 0 ? query.Take : null,
                        Projection = Builders<JobState>.Projection.Include("_id").Include(TypeElementName).Include(StatusElementName)
                            .Include(CreatedElementName).Include(ExecutionIdElementName).Include("statusChanges.occurred").Include("statusChanges.status")
                            .Include("statusChanges.exceptionMessages").Include("statusChanges.reasonCode")
                    }).ConfigureAwait(false);
                var summaries = ImmutableList.CreateBuilder<JobSummary>();
                while (await cursor.MoveNextAsync().ConfigureAwait(false))
                {
                    foreach (var document in cursor.Current)
                    {
                        // The projection omits the request, so the state serializer does not resolve its CLR type.
                        summaries.Add(JobSummary.FromState(BsonSerializer.Deserialize<JobState>(document)));
                    }
                }
                return summaries.ToImmutable();
            }).ConfigureAwait(false);
            return Catch.Success(page);
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<bool>> TryFailJob(JobId jobId, Guid? expectedExecutionId, JobStatus[] expectedStatuses, int expectedStatusChanges, JobStatusChanged change)
    {
        try
        {
            if (expectedStatuses.Length == 0)
            {
                return false;
            }

            var filters = Builders<JobState>.Filter;
            var filter = GetIdFilter<JobState>(jobId) & ExecutionFilter<JobState>(expectedExecutionId) &
                         filters.In(new StringFieldDefinition<JobState, JobStatus>(StatusElementName), expectedStatuses) & StatusHistorySizeFilter(expectedStatusChanges);
            var patch = Builders<JobState>.Update.Set(StatusElementName, JobStatus.Failed).Push("statusChanges", change);
            var updated = await Collection.UpdateOneAsync(filter, patch, new UpdateOptions { IsUpsert = false }).ConfigureAwait(false);
            return updated.MatchedCount == 1;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
#pragma warning restore SA1202

    static FilterDefinition<JobState> StatusHistorySizeFilter(int expectedStatusChanges)
    {
        var filters = Builders<JobState>.Filter;
        var history = filters.Size("statusChanges", expectedStatusChanges);
        return expectedStatusChanges == 0 ? history | filters.Exists("statusChanges", false) : history;
    }

    static FilterDefinition<JobState> SummaryCursorFilter(JobQuery query)
    {
        var filters = Builders<JobState>.Filter;
        var created = new StringFieldDefinition<JobState, DateTimeOffset>(CreatedElementName);
        var id = new StringFieldDefinition<JobState, Guid>("_id");
        var bounds = filters.Empty;
        if (query.After is { } after)
        {
            bounds &= filters.Gt(created, after.Created) | (filters.Eq(created, after.Created) & filters.Gt(id, after.Id.Value));
        }
        if (query.Through is { } through)
        {
            bounds &= filters.Lt(created, through.Created) | (filters.Eq(created, through.Created) & filters.Lte(id, through.Id.Value));
        }
        return bounds;
    }
}
