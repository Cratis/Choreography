// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Data;
using System.Linq.Expressions;
using System.Reactive.Subjects;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OneOf.Types;
using JobError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Storage.Sql.Jobs;

/// <summary>
/// Represents an implementation of <see cref="IJobStorage"/> using SQL.
/// </summary>
/// <remarks>
/// Initializes a new instance of the <see cref="JobStorage"/> class.
/// </remarks>
/// <param name="contextFactory">Factory creating the <see cref="JobsDbContext"/> for the scope and namespace being stored for.</param>
/// <param name="jobTypes">The <see cref="IJobTypes"/> that knows about job types.</param>
/// <param name="hostJsonSerializerOptions">The host-provided <see cref="JsonSerializerOptions"/>. SQL storage derives its own options by adding <see cref="JobStateConverter"/> so the polymorphic <c lang="csharp">JobState.Request</c> deserializes regardless of which options the host registered.</param>
public class JobStorage(
    Func<JobsDbContext> contextFactory,
    IJobTypes jobTypes,
    JsonSerializerOptions hostJsonSerializerOptions) : IJobStorage, IJobWindowStorage
{
    static readonly JobStatus[] _terminalStatuses = [JobStatus.CompletedSuccessfully, JobStatus.CompletedWithFailures, JobStatus.Failed];
    readonly Func<JobsDbContext> _contextFactory = contextFactory;
    readonly IJobTypes _jobTypes = jobTypes;
    readonly JsonSerializerOptions _jsonSerializerOptions = WithJobStateConverter(hostJsonSerializerOptions, jobTypes);
    readonly ILogger<JobStorage> _logger = NullLogger<JobStorage>.Instance;
    volatile JobWindowCapabilities _windowCapabilities;

    /// <summary>
    /// Initializes a new instance of the <see cref="JobStorage"/> class with logging.
    /// </summary>
    /// <param name="contextFactory">Factory creating the jobs context.</param>
    /// <param name="jobTypes">The registered job types.</param>
    /// <param name="hostJsonSerializerOptions">The host-provided serializer options.</param>
    /// <param name="logger">The logger.</param>
    public JobStorage(
        Func<JobsDbContext> contextFactory,
        IJobTypes jobTypes,
        JsonSerializerOptions hostJsonSerializerOptions,
        ILogger<JobStorage> logger)
        : this(contextFactory, jobTypes, hostJsonSerializerOptions) => _logger = logger;

    /// <inheritdoc/>
    /// <remarks>
    /// SQLite does not advertise <see cref="JobWindowCapabilities.OrderedSummaries"/> because its legacy summary page
    /// selects keys and rows separately. A replacement between reads can invalidate the cursor bounds. SQLite still
    /// supports conditional writes, including history-fenced terminal removal.
    /// </remarks>
    public JobWindowCapabilities Capabilities
    {
        get
        {
            if (_windowCapabilities == JobWindowCapabilities.None)
            {
                const JobWindowCapabilities ConditionalWrites = JobWindowCapabilities.ConditionalFail |
                    JobWindowCapabilities.FencedRemoval | JobWindowCapabilities.ReasonCode;
                using var dbContext = _contextFactory();
                _windowCapabilities = dbContext.Database.IsSqlite() ? ConditionalWrites : ConditionalWrites | JobWindowCapabilities.OrderedSummaries;
            }
            return _windowCapabilities;
        }
    }

    /// <inheritdoc/>
    public async Task<Catch<JobState, JobError>> GetJob(JobId jobId)
    {
        try
        {
            await using var dbContext = _contextFactory();
            var job = await dbContext.Jobs.FirstOrDefaultAsync(j => j.Id == jobId.Value);
            return job is not null ? job.ToJobState(_jsonSerializerOptions) : JobError.NotFound;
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
            await using var dbContext = _contextFactory();
            return await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                // A transaction of its own cannot read from a snapshot that was taken before the question.
                await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                return !await dbContext.Jobs.AnyAsync(job => job.Id == jobId.Value);
            });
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
            await using var dbContext = _contextFactory();
            var type = await dbContext.Jobs.AsNoTracking()
                .Where(job => job.Id == jobId.Value)
                .Select(job => job.Type)
                .FirstOrDefaultAsync();
            return type is not null ? new JobType(type) : JobError.NotFound;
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
            await using var dbContext = _contextFactory();
            var query = dbContext.Jobs.AsQueryable();

            if (statuses.Length > 0)
            {
                query = query.Where(j => statuses.Contains(j.Status));
            }

            var jobs = await query.ToListAsync();

            // This read (also used by ObserveJobs) has no paging or counting. Check each row before
            // converting its request, including when a custom registry cannot enumerate its types.
            return jobs.Where(IsRegistered).Select(j => j.ToJobState(_jsonSerializerOptions)).ToImmutableList();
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
            await using var dbContext = _contextFactory();
            var predicate = FinalizedStopFilter.For(dbContext, out var table);
            if (predicate is null)
            {
                // No storage-side predicate for this provider: read, then leave the finalized stops out.
                var all = await GetJobs(statuses);
                return all.Match<Catch<IImmutableList<JobState>>>(
                    jobs => jobs.Where(job => !(job.Status is JobStatus.Stopped && job.StopFinalized)).ToImmutableList(),
                    exception => exception);
            }

            var sql = $"SELECT * FROM {table} WHERE {predicate}";
            var query = dbContext.Jobs.FromSqlRaw(sql);
            if (statuses.Length > 0)
            {
                query = query.Where(j => statuses.Contains(j.Status));
            }

            var rows = await query.ToListAsync();
            return rows.Where(IsRegistered).Select(j => j.ToJobState(_jsonSerializerOptions)).ToImmutableList();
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
            await using var dbContext = _contextFactory();
            var jobs = dbContext.Jobs.AsQueryable();

            if (query.Type is { } type)
            {
                jobs = jobs.Where(job => job.Type == type.Value);
            }
            if (query.Statuses.Count > 0)
            {
                jobs = jobs.Where(job => query.Statuses.Contains(job.Status));
            }
            List<Job> rows;
            if (dbContext.Database.IsSqlite())
            {
                rows = await GetPageOnSqlite(dbContext, jobs, query);
            }
            else
            {
                if (query.CreatedBefore is { } createdBefore)
                {
                    jobs = jobs.Where(job => job.Created < createdBefore);
                }

                jobs = jobs.OrderBy(job => job.Created).ThenBy(job => job.Id).Skip(Math.Max(0, query.Skip));
                if (query.Take > 0)
                {
                    jobs = jobs.Take(query.Take);
                }
                rows = await jobs.ToListAsync();
            }
            return rows.Where(IsRegistered).Select(job => job.ToJobState(_jsonSerializerOptions)).ToImmutableList();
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
            // A simple subject seeded with the current data; this could be enhanced with actual database change
            // tracking in the future.
            var subject = new BehaviorSubject<IEnumerable<JobState>>([]);

            Task.Run(async () =>
            {
                var jobs = await GetJobs(statuses);
                if (jobs.TryPickT0(out var jobList, out var error))
                {
                    subject.OnNext(jobList);
                }
                else
                {
                    subject.OnError(error);
                }
            });

            return subject;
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
            await using var dbContext = _contextFactory();
            var job = await dbContext.Jobs.FirstOrDefaultAsync(j => j.Id == jobId.Value);
            if (job is not null)
            {
                dbContext.Jobs.Remove(job);
                await dbContext.SaveChangesAsync();
            }
            return Catch.Success();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <inheritdoc/>
    public Task<Catch<bool>> RemoveTerminal(JobId jobId) => RemoveTerminalCore(jobId, job => true, null, null);

    /// <inheritdoc/>
    public Task<Catch<bool>> RemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore) =>
        RemoveTerminalCore(jobId, job => job.ExecutionId == expectedExecutionId, createdBefore, null);

    /// <inheritdoc/>
    public Task<Catch<bool>> RemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore, int expectedStatusChanges) =>
        expectedStatusChanges < 0
            ? Task.FromResult(Catch.Success(false))
            : RemoveTerminalCore(jobId, job => job.ExecutionId == expectedExecutionId, createdBefore, expectedStatusChanges);

    /// <inheritdoc/>
    public Task<Catch<bool>> TryReopenFailed<TJobState>(JobId jobId, Guid? expectedExecutionId, TJobState reopened) =>
        TryReopen(jobId, expectedExecutionId, JobStatus.Failed, reopened);

    /// <inheritdoc/>
    public async Task<Catch<bool>> TryReopen<TJobState>(JobId jobId, Guid? expectedExecutionId, JobStatus expectedStatus, TJobState reopened)
    {
        try
        {
            var state = (JobState)(object)reopened!;
            var json = JsonSerializer.Serialize(reopened, _jsonSerializerOptions);
            await using var dbContext = _contextFactory();
            var updated = await dbContext.Jobs
                .Where(job => job.Id == jobId.Value && job.Status == expectedStatus && job.ExecutionId == expectedExecutionId)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(job => job.Type, state.Type.Value)
                    .SetProperty(job => job.Status, state.Status)
                    .SetProperty(job => job.Created, state.Created)
                    .SetProperty(job => job.ExecutionId, state.ExecutionId)
                    .SetProperty(job => job.StateJson, json));
            return updated == 1;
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

            await using var dbContext = _contextFactory();
            var job = await dbContext.Jobs.FirstOrDefaultAsync(j => j.Id == jobId.Value);

            if (job is null)
            {
                return JobError.NotFound;
            }

            if (string.IsNullOrEmpty(job.StateJson))
            {
                return JobError.NotFound;
            }

            var jobState = JsonSerializer.Deserialize<TJobState>(job.StateJson, _jsonSerializerOptions);
            if (jobState is JobState state)
            {
                state.ExecutionId = job.ExecutionId;
            }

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

            await using var dbContext = _contextFactory();

            var job = new Job
            {
                Id = jobId.Value,
                StateJson = JsonSerializer.Serialize(state, _jsonSerializerOptions)
            };

            // Try to extract common properties from the job state if it inherits from JobState
            if (state is JobState jobState)
            {
                job.Type = jobState.Type.Value;
                job.Status = jobState.Status;
                job.Created = jobState.Created;
                job.ExecutionId = jobState.ExecutionId;
            }

            await dbContext.Jobs.Upsert(job);
            await dbContext.SaveChangesAsync();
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

            if (_jobTypes.GetFor(typeof(TJobType)).TryPickT1(out _, out var jobType))
            {
                return JobError.TypeIsNotAssociatedWithAJobType;
            }

            await using var dbContext = _contextFactory();
            var jobTypeValue = jobType.Value;
            var query = dbContext.Jobs.Where(j => j.Type == jobTypeValue);

            if (statuses.Length > 0)
            {
                query = query.Where(j => statuses.Contains(j.Status));
            }

            var jobs = await query.ToListAsync();
            var jobStates = new List<TJobState>();

            foreach (var job in jobs.Where(IsRegistered))
            {
                if (!string.IsNullOrEmpty(job.StateJson))
                {
                    var jobState = JsonSerializer.Deserialize<TJobState>(job.StateJson, _jsonSerializerOptions);
                    if (jobState is not null)
                    {
                        jobStates.Add(jobState);
                    }
                }
            }

            return jobStates.ToImmutableList();
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    static async Task<List<Job>> GetPageOnSqlite(JobsDbContext dbContext, IQueryable<Job> filtered, JobQuery query)
    {
        // SQLite stores DateTimeOffset as offset-preserving TEXT: server comparison/ordering is unsupported,
        // and text order differs from instant order. Keep the format for existing databases during rolling upgrades.
        var keys = await filtered.Select(job => new { job.Id, job.Created }).ToListAsync();
        var page = keys.Where(key => query.CreatedBefore is null || key.Created < query.CreatedBefore)
            .OrderBy(key => key.Created)
            .ThenBy(key => key.Id)
            .Skip(Math.Max(0, query.Skip));
        if (query.Take > 0)
        {
            page = page.Take(query.Take);
        }

        var ids = page.Select(key => key.Id).ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        var rows = await dbContext.Jobs.Where(job => ids.Contains(job.Id)).ToListAsync();
        var positions = ids.Select((id, index) => (id, index)).ToDictionary(position => position.id, position => position.index);
        return rows.OrderBy(job => positions[job.Id]).ToList();
    }

    static JsonSerializerOptions WithJobStateConverter(JsonSerializerOptions source, IJobTypes jobTypes)
    {
        // The host's JsonSerializerOptions may not include JobStateConverter. JobState.Request is an IJobRequest
        // interface and cannot be deserialized by the default object converter, so register JobStateConverter
        // explicitly here. Clone the options to avoid mutating a shared singleton.
        if (source.Converters.Any(c => c is JobStateConverter))
        {
            return source;
        }

        var derived = new JsonSerializerOptions(source);
        derived.Converters.Add(new JobStateConverter(jobTypes));
        return derived;
    }

    static Task<bool> DeleteWithMatchingHistory(JobsDbContext dbContext, IQueryable<Job> query, int expectedStatusChanges) =>
        dbContext.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            // Keep the history check and delete in the same transaction: ResumeFailed preserves the execution ID.
            await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var json = await query.Select(job => job.StateJson).SingleOrDefaultAsync();
            if (json is null)
            {
                return false;
            }

            using var state = JsonDocument.Parse(json);
            var count = state.RootElement.TryGetProperty("statusChanges", out var changes) && changes.ValueKind == JsonValueKind.Array
                ? changes.GetArrayLength()
                : 0;
            if (count != expectedStatusChanges)
            {
                return false;
            }

            var deleted = await query.ExecuteDeleteAsync();
            await transaction.CommitAsync();
            return deleted == 1;
        });

    static async Task<IQueryable<Job>?> ApplyCreationCutoff(JobsDbContext dbContext, IQueryable<Job> query, DateTimeOffset cutoff)
    {
        if (!dbContext.Database.IsSqlite())
        {
            return query.Where(job => job.Created < cutoff);
        }

        // SQLite stores offsets as text. Compare instants on read and include that exact value in the delete.
        var created = await query.Select(job => (DateTimeOffset?)job.Created).SingleOrDefaultAsync();
        return created is { } occurred && occurred < cutoff ? query.Where(job => job.Created == occurred) : null;
    }

    async Task<Catch<bool>> RemoveTerminalCore(
        JobId jobId, Expression<Func<Job, bool>> executionFilter, DateTimeOffset? createdBefore, int? expectedStatusChanges)
    {
        try
        {
            await using var dbContext = _contextFactory();
            var query = dbContext.Jobs.Where(job => job.Id == jobId.Value && _terminalStatuses.Contains(job.Status)).Where(executionFilter);
            if (createdBefore is { } cutoff)
            {
                query = await ApplyCreationCutoff(dbContext, query, cutoff);
            }
            if (query is null)
            {
                return false;
            }
            return expectedStatusChanges is { } expected
                ? await DeleteWithMatchingHistory(dbContext, query, expected)
                : await query.ExecuteDeleteAsync() == 1;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    bool IsRegistered(Job job)
    {
        var jobType = new JobType(job.Type);
        if (_jobTypes.GetClrTypeFor(jobType).IsSuccess)
        {
            return true;
        }

        _logger.SkippingUnknownJobType(job.Id, jobType);
        return false;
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
            await using var dbContext = _contextFactory();
            var sqlite = dbContext.Database.IsSqlite();
            var projection = ProjectJobHistory(dbContext);
            var jobs = sqlite ? dbContext.Jobs.AsNoTracking() : projection;
            if (query.Type is { } type)
            {
                jobs = jobs.Where(job => job.Type == type.Value);
            }
            if (query.Statuses.Count > 0)
            {
                jobs = jobs.Where(job => query.Statuses.Contains(job.Status));
            }

            var rows = sqlite
                ? await JobSummaryPaging.GetPageOnSqlite(jobs, projection, query)
                : await JobSummaryPaging.GetPage(jobs, query);
            return rows.Select(ToSummary).ToImmutableList();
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
            await using var dbContext = _contextFactory();
            return await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                dbContext.ChangeTracker.Clear();

                // Serializable isolation prevents a concurrent write or delete between checking the JSON history and
                // writing the patch. EF updates the existing row only, never a replacement upsert.
                await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);
                var job = await dbContext.Jobs.SingleOrDefaultAsync(job =>
                    job.Id == jobId.Value && job.ExecutionId == expectedExecutionId && expectedStatuses.Contains(job.Status));
                if (job is null)
                {
                    return false;
                }

                var state = JsonNode.Parse(job.StateJson)!.AsObject();
                var changes = state["statusChanges"]?.AsArray() ?? new JsonArray();
                if (changes.Count != expectedStatusChanges)
                {
                    return false;
                }

                changes.Add(JsonSerializer.SerializeToNode(change, _jsonSerializerOptions));
                if (changes.Parent is null)
                {
                    state["statusChanges"] = changes;
                }
                state["status"] = JsonSerializer.SerializeToNode(JobStatus.Failed, _jsonSerializerOptions);
                job.Status = JobStatus.Failed;
                job.StateJson = state.ToJsonString();
                await dbContext.SaveChangesAsync();
                await transaction.CommitAsync();
                return true;
            });
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

#pragma warning restore SA1202

    static IQueryable<Job> ProjectJobHistory(JobsDbContext dbContext)
    {
        var entity = dbContext.Model.FindEntityType(typeof(Job))!;
        var table = entity.GetTableName()!;
        var schema = entity.GetSchema();
        var store = StoreObjectIdentifier.Table(table, schema);
        var helper = dbContext.GetService<ISqlGenerationHelper>();
        string Column(string property) => helper.DelimitIdentifier(entity.FindProperty(property)!.GetColumnName(store)!);

        var state = Column(nameof(Job.StateJson));

        // Alias just the history as StateJson, so the payload and other state never leave the database.
        var history = dbContext.Database.ProviderName switch
        {
            "Microsoft.EntityFrameworkCore.Sqlite" => $"CASE WHEN json_valid({state}) THEN COALESCE(json_extract({state}, '$.statusChanges'), '[]') ELSE '[]' END",
            "Npgsql.EntityFrameworkCore.PostgreSQL" => $"COALESCE({state} -> 'statusChanges', '[]'::jsonb)",
            "Microsoft.EntityFrameworkCore.SqlServer" => $"COALESCE(JSON_QUERY(CASE WHEN ISJSON({state}) = 1 THEN {state} END, '$.statusChanges'), N'[]')",
            _ => throw new NotSupportedException("The database provider cannot project job status history.")
        };
        var sql = $"SELECT {Column(nameof(Job.Id))}, {Column(nameof(Job.Type))}, {Column(nameof(Job.Status))}, {Column(nameof(Job.Created))}, {Column(nameof(Job.ExecutionId))}, {history} AS {state} FROM {helper.DelimitIdentifier(table, schema)}";
        return dbContext.Jobs.FromSqlRaw(sql).AsNoTracking();
    }

    JobSummary ToSummary(Job job)
    {
        using var history = JsonDocument.Parse(job.StateJson);
        var changes = history.RootElement;
        var count = changes.ValueKind == JsonValueKind.Array ? changes.GetArrayLength() : 0;
        var latest = count > 0 ? changes[count - 1].Deserialize<JobStatusChanged>(_jsonSerializerOptions) : null;
        var previous = job.Status is JobStatus.Failed && count > 1
            ? changes[count - 2].Deserialize<JobStatusChanged>(_jsonSerializerOptions)?.Status ?? JobStatus.None
            : JobStatus.None;
        var type = new JobType(job.Type);
        return new(job.Id, type, job.Status, job.Created, count, latest?.Occurred, job.ExecutionId)
        {
            HasRunningCheckpoint = job.Status is JobStatus.Running && count > 0 && JobSummary.HasRunningCheckpointIn(
                changes.EnumerateArray().Select(change => change.Deserialize<JobStatusChanged>(_jsonSerializerOptions)?.Status ?? JobStatus.None)),
            WasFailedByUnresolvableJobWindow = JobSummary.IsUnresolvableRunningFailure(type, previous, latest)
        };
    }
}
