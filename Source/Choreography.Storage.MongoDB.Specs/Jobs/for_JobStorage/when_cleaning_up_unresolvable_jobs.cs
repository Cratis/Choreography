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
    readonly JobStatusChanged _previous = new() { Status = JobStatus.Running, Occurred = DateTimeOffset.UnixEpoch };
    readonly JobStatusChanged _failure = new() { Status = JobStatus.Failed, Occurred = DateTimeOffset.UnixEpoch.AddHours(1) };
    Catch<IImmutableList<JobSummary>> _summaries;
    Catch<bool> _applied;
    Catch<bool> _notApplied;
    BsonDocument _filter;
    BsonDocument _patch;
    FindOptions<JobState, BsonDocument> _findOptions;
    UpdateOptions _updateOptions;

    static RenderArgs<JobState> RenderArgs => new(BsonSerializer.LookupSerializer<JobState>(), BsonSerializer.SerializerRegistry);

    void Establish()
    {
        _unknownJob.Remove("request");
        _unknownJob["statusChanges"] = new BsonArray { _previous.ToBsonDocument() };
        _collection.FindAsync(
            Arg.Any<FilterDefinition<JobState>>(),
            Arg.Do<FindOptions<JobState, BsonDocument>>(options => _findOptions = options),
            Arg.Any<CancellationToken>()).Returns(_ => Cursor([_unknownJob]));
        _collection.UpdateOneAsync(
            Arg.Do<FilterDefinition<JobState>>(filter => _filter = filter.Render(RenderArgs)),
            Arg.Do<UpdateDefinition<JobState>>(update => _patch = update.Render(RenderArgs).AsBsonDocument),
            Arg.Do<UpdateOptions>(options => _updateOptions = options),
            Arg.Any<CancellationToken>()).Returns(new UpdateResult.Acknowledged(1, 1, null), new UpdateResult.Acknowledged(0, 0, null));
    }

    async Task Because()
    {
        _summaries = await _storage.GetJobSummaries(new JobQuery { Statuses = _interrupted, Skip = 1, Take = 2 });
        _applied = await _storage.TryFailJob(_firstJob.Id, _interrupted, 1, _failure);
        _notApplied = await _storage.TryFailJob(_firstJob.Id, _interrupted, 1, _failure);
    }

    [Fact]
    void should_list_an_unknown_type_and_its_status_history() => _summaries.AsT0.Single().ShouldEqual(
        new JobSummary(_firstJob.Id, new JobType("RemovedJob"), JobStatus.Running, _firstJob.Created, 1, _previous.Occurred));

    [Fact]
    void should_project_only_metadata_from_the_requested_page()
    {
        var projection = _findOptions.Projection.Render(RenderArgs).Document;
        projection.Contains("request").ShouldBeFalse();
        projection["statusChanges.occurred"].AsInt32.ShouldEqual(1);
        _findOptions.Skip.ShouldEqual(1);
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
        _filter["status"]["$in"].AsBsonArray.ShouldEqual(new BsonArray { (int)JobStatus.Running, (int)JobStatus.StartingSteps });
        _filter["statusChanges"]["$size"].AsInt32.ShouldEqual(1);
        _patch["$set"].AsBsonDocument.ShouldEqual(new BsonDocument("status", (int)JobStatus.Failed));
        _patch["$push"].AsBsonDocument.ShouldEqual(new BsonDocument("statusChanges", _failure.ToBsonDocument()));
    }
}
