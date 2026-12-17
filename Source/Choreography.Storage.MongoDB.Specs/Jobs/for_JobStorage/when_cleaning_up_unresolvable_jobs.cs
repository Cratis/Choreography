// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage;

public class when_cleaning_up_unresolvable_jobs : given.a_job_storage
{
    static readonly JobStatus[] _interrupted = [JobStatus.Running, JobStatus.StartingSteps];
    readonly Guid _executionId = Guid.NewGuid();
    readonly JobStatusChanged _starting = new() { Status = JobStatus.StartingSteps, Occurred = DateTimeOffset.UnixEpoch.AddSeconds(-1) };
    readonly JobStatusChanged _previous = new() { Status = JobStatus.Running, Occurred = DateTimeOffset.UnixEpoch };
    readonly JobStatusChanged _failure = new() { Status = JobStatus.Failed, Occurred = DateTimeOffset.UnixEpoch.AddHours(1) };
    Catch<IImmutableList<JobSummary>> _summaries;
    Catch<bool> _applied;
    Catch<bool> _notApplied;
    BsonDocument _cursorFilter;
    BsonDocument _filter;
    BsonDocument _legacyFilter;
    BsonDocument _patch;
    FindOptions<JobState, BsonDocument> _findOptions;
    UpdateOptions _updateOptions;

    static RenderArgs<JobState> RenderArgs => new(BsonSerializer.LookupSerializer<JobState>(), BsonSerializer.SerializerRegistry);

    void Establish()
    {
        _unknownJob.Remove("request");
        _unknownJob["executionId"] = new BsonBinaryData(_executionId, GuidRepresentation.Standard);
        _unknownJob["statusChanges"] = new BsonArray { _starting.ToBsonDocument(), _previous.ToBsonDocument() };
        _collection.FindAsync(
            Arg.Do<FilterDefinition<JobState>>(filter => _cursorFilter = filter.Render(RenderArgs)),
            Arg.Do<FindOptions<JobState, BsonDocument>>(options => _findOptions = options),
            Arg.Any<CancellationToken>()).Returns(_ => Cursor([_unknownJob]));
        _collection.UpdateOneAsync(
            Arg.Do<FilterDefinition<JobState>>(filter => _filter = filter.Render(RenderArgs)),
            Arg.Do<UpdateDefinition<JobState>>(update => _patch = update.Render(RenderArgs).AsBsonDocument),
            Arg.Do<UpdateOptions>(options => _updateOptions = options),
            Arg.Any<CancellationToken>()).Returns(new UpdateResult.Acknowledged(0, 0, null), new UpdateResult.Acknowledged(1, 1, null));
    }

    async Task Because()
    {
        _summaries = await _storage.GetJobSummaries(new JobQuery { Statuses = _interrupted, After = (_secondJob.Created, _secondJob.Id), Take = 2 });
        _notApplied = await _storage.TryFailJob(_firstJob.Id, null, _interrupted, 2, _failure);
        _legacyFilter = _filter;
        _applied = await _storage.TryFailJob(_firstJob.Id, _executionId, _interrupted, 2, _failure);
    }

    [Fact]
    void should_list_an_unknown_type_and_its_status_history() => _summaries.AsT0.Single().ShouldEqual(
        new JobSummary(_firstJob.Id, new JobType("RemovedJob"), JobStatus.Running, _firstJob.Created, 2, _previous.Occurred, _executionId) { HasRunningCheckpoint = true });

    [Fact]
    void should_project_only_metadata_from_the_requested_page()
    {
        var projection = _findOptions.Projection.Render(RenderArgs).Document;
        projection.Contains("request").ShouldBeFalse();
        projection["statusChanges.occurred"].AsInt32.ShouldEqual(1);
        projection["statusChanges.status"].AsInt32.ShouldEqual(1);
        _findOptions.Skip.ShouldBeNull();
        var after = _cursorFilter["$and"].AsBsonArray.Select(clause => clause["$or"].AsBsonArray)
            .Single(branches => branches.Any(branch => branch.AsBsonDocument.Contains("created")));
        after[0]["created"]["$gt"].ShouldEqual(after[1]["created"]);
        after[1]["_id"]["$gt"].ShouldEqual(new BsonBinaryData(_secondJob.Id.Value, GuidRepresentation.Standard));
        _findOptions.Limit.ShouldEqual(2);
        _findOptions.Sort.Render(RenderArgs).Names.ShouldEqual(["created", "_id"]);
    }

    [Fact]
    void should_patch_only_the_matching_existing_job()
    {
        _applied.AsT0.ShouldBeTrue();
        _notApplied.AsT0.ShouldBeFalse();
        _updateOptions.IsUpsert.ShouldBeFalse();
        _filter["_id"].ShouldEqual(_unknownJob["_id"]);
        _filter["executionId"].ShouldEqual(_unknownJob["executionId"]);
        _legacyFilter["executionId"].ShouldEqual(BsonNull.Value);
        _filter["status"]["$in"].AsBsonArray.ShouldEqual(new BsonArray { (int)JobStatus.Running, (int)JobStatus.StartingSteps });
        _filter["statusChanges"]["$size"].AsInt32.ShouldEqual(2);
        _patch["$set"].AsBsonDocument.ShouldEqual(new BsonDocument("status", (int)JobStatus.Failed));
        _patch["$push"].AsBsonDocument.ShouldEqual(new BsonDocument("statusChanges", _failure.ToBsonDocument()));
    }
}
