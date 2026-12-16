// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Storage.Sql.for_JobStorage;

public class when_cleaning_up_unresolvable_jobs : given.jobs_in_storage
{
    static readonly JobStatus[] _interrupted = [JobStatus.Running, JobStatus.PreparingJob, JobStatus.PreparingSteps, JobStatus.StartingSteps];
    readonly JobId _missing = JobId.New();
    readonly Guid _executionId = Guid.NewGuid();
    readonly JobStatusChanged _starting = new() { Status = JobStatus.StartingSteps, Occurred = DateTimeOffset.UnixEpoch.AddSeconds(-1) };
    readonly JobStatusChanged _started = new() { Status = JobStatus.Running, Occurred = DateTimeOffset.UnixEpoch };
    readonly JobStatusChanged _failed = new() { Status = JobStatus.Failed, Occurred = DateTimeOffset.UnixEpoch.AddHours(1), ExceptionMessages = ["Job type not registered"] };
    Catch<IImmutableList<JobSummary>> _summaries;
    Catch<bool> _firstFailed;
    Catch<bool> _applied;
    Catch<bool> _differentHistory;
    Catch<bool> _differentStatus;
    Catch<bool> _differentExecution;
    Catch<bool> _expectedLegacy;
    Catch<bool> _notFound;

    Task Establish()
    {
        _firstJob.Id = Guid.Parse("00000000-0000-0000-0000-000000000001");
        _firstJob.Created = _started.Occurred;
        _unknownJob.Id = Guid.Parse("00000000-0000-0000-0000-000000000002");
        _unknownJob.Created = _firstJob.Created;
        _unknownJob.ExecutionId = _executionId;
        var state = JsonNode.Parse(_unknownJob.StateJson)!;
        state["statusChanges"] = JsonSerializer.SerializeToNode(new[] { _starting, _started }, _serializerOptions);
        _unknownJob.StateJson = state.ToJsonString();
        _secondJob.Created = _started.Occurred.AddSeconds(2);
        return WithJobs(ToEntity(_firstJob), _unknownJob, ToEntity(_secondJob));
    }

    async Task Because()
    {
        var id = (JobId)_unknownJob.Id;
        var first = (await _storage.GetJobSummaries(new JobQuery { Statuses = [JobStatus.Running], Take = 1 })).AsT0.Single();
        _firstFailed = await _storage.TryFailJob(first.Id, null, _interrupted, first.StatusChanges, _failed);
        _summaries = await _storage.GetJobSummaries(new JobQuery { Statuses = [JobStatus.Running], After = (first.Created, first.Id), Take = 1 });
        _differentHistory = await _storage.TryFailJob(id, _executionId, _interrupted, 0, _failed);
        _differentStatus = await _storage.TryFailJob(id, _executionId, [JobStatus.Stopped], 2, _failed);
        _differentExecution = await _storage.TryFailJob(id, Guid.NewGuid(), _interrupted, 2, _failed);
        _expectedLegacy = await _storage.TryFailJob(id, null, _interrupted, 2, _failed);
        _applied = await _storage.TryFailJob(id, _executionId, _interrupted, 2, _failed);
        _notFound = await _storage.TryFailJob(_missing, null, _interrupted, 2, _failed);
    }

    [Fact]
    void should_page_to_the_unknown_job_even_after_the_cursor_job_leaves_the_status_set()
    {
        _firstFailed.AsT0.ShouldBeTrue();
        _summaries.AsT0.Single().ShouldEqual(new JobSummary(_unknownJob.Id, new JobType(_unknownJob.Type), JobStatus.Running, _unknownJob.Created, 2, _started.Occurred, _executionId)
        {
            HasRunningCheckpoint = true
        });
    }

    [Fact]
    async Task should_fail_the_job_without_losing_the_request_or_prior_history()
    {
        _applied.AsT0.ShouldBeTrue();
        await using var context = CreateContext();
        var job = (await context.Jobs.FindAsync([_unknownJob.Id], TestContext.Current.CancellationToken))!;
        job.Status.ShouldEqual(JobStatus.Failed);
        using var state = JsonDocument.Parse(job.StateJson);
        state.RootElement.GetProperty("request").GetInt32().ShouldEqual(42);
        state.RootElement.GetProperty("status").GetInt32().ShouldEqual((int)JobStatus.Failed);
        var changes = state.RootElement.GetProperty("statusChanges").Deserialize<JobStatusChanged[]>(_serializerOptions)!;
        changes.Select(change => change.Status).ShouldEqual([JobStatus.StartingSteps, JobStatus.Running, JobStatus.Failed]);
        changes[2].ExceptionMessages.ShouldEqual(_failed.ExceptionMessages);
    }

    [Fact]
    async Task should_not_write_when_preconditions_do_not_hold()
    {
        _differentHistory.AsT0.ShouldBeFalse();
        _differentStatus.AsT0.ShouldBeFalse();
        _differentExecution.AsT0.ShouldBeFalse();
        _expectedLegacy.AsT0.ShouldBeFalse();
        _notFound.AsT0.ShouldBeFalse();
        await using var context = CreateContext();
        (await context.Jobs.FindAsync([_missing.Value], TestContext.Current.CancellationToken)).ShouldBeNull();
    }
}
