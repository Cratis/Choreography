// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage;

public class when_recording_a_counted_outcome : given.a_job_storage
{
    readonly JobStepId _previous = JobStepId.New();
    readonly JobStepId _counted = JobStepId.New();
    BsonDocument _update;

    void Establish()
    {
        _firstJob.CompletedStepsCounted = [_previous, _counted];
        _firstJob.Progress.SuccessfulSteps = 2;
        _collection.UpdateOneAsync(
            Arg.Any<FilterDefinition<JobState>>(),
            Arg.Any<UpdateDefinition<JobState>>(),
            Arg.Is<UpdateOptions>(options => options == null || !options.IsUpsert),
            Arg.Any<CancellationToken>()).Returns(call =>
        {
            var render = new RenderArgs<JobState>(BsonSerializer.LookupSerializer<JobState>(), BsonSerializer.SerializerRegistry);
            call.Arg<FilterDefinition<JobState>>().Render(render).ShouldEqual(new BsonDocument("_id", _firstJob.ToBsonDocument()["_id"]));
            _update = call.Arg<UpdateDefinition<JobState>>().Render(render).AsBsonDocument;
            return new UpdateResult.Acknowledged(1, 1, null);
        });
    }

    async Task Because() => (await _storage.RecordCountedOutcome(_firstJob.Id, _counted, _firstJob)).AsT0.ShouldBeTrue();

    [Fact] void should_add_only_the_new_id_with_set_semantics_and_checkpoint_progress_in_the_same_update()
    {
        var stored = _firstJob.ToBsonDocument();
        _update.ShouldEqual(new BsonDocument
        {
            { "$addToSet", new BsonDocument("completedStepsCounted", stored["completedStepsCounted"].AsBsonArray[1]) },
            { "$set", new BsonDocument("progress", stored["progress"]) }
        });
    }
}
