// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage;

public class when_recording_a_counted_outcome_for_a_derived_state : given.a_job_storage
{
    readonly JobStepId _counted = JobStepId.New();
    BsonDocument _update;

    void Establish()
    {
        var derived = new DerivedJobState { Id = _firstJob.Id, Type = KnownJobType, Status = JobStatus.Running, CompletedStepsCounted = [_counted] };
        _collection.UpdateOneAsync(
            Arg.Any<FilterDefinition<JobState>>(),
            Arg.Any<UpdateDefinition<JobState>>(),
            Arg.Is<UpdateOptions>(options => options == null || !options.IsUpsert),
            Arg.Any<CancellationToken>()).Returns(call =>
        {
            var render = new RenderArgs<JobState>(BsonSerializer.LookupSerializer<JobState>(), BsonSerializer.SerializerRegistry);
            _update = call.Arg<UpdateDefinition<JobState>>().Render(render).AsBsonDocument;
            return new UpdateResult.Acknowledged(1, 1, null);
        });
        _derived = derived;
    }

    DerivedJobState _derived;

    async Task Because() => (await _storage.RecordCountedOutcome(_derived.Id, _counted, _derived)).AsT0.ShouldBeTrue();

    [Fact] void should_use_the_bounded_update_instead_of_falling_back() => _update.Contains("$addToSet").ShouldBeTrue();

    public class DerivedJobState : JobState;
}
