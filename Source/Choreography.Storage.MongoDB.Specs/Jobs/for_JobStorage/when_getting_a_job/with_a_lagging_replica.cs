// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Driver;
using JobError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage.when_getting_a_job;

public class with_a_lagging_replica : given.a_job_storage
{
    Catch<JobState, JobError> _result;

    void Establish()
    {
        var replica = Substitute.For<IAsyncCursor<JobState>>();
        var primary = Substitute.For<IAsyncCursor<JobState>>();
        primary.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(true, false);
        primary.Current.Returns([_firstJob]);
        _collection.FindAsync(Arg.Any<FilterDefinition<JobState>>(), Arg.Any<FindOptions<JobState, JobState>>(), Arg.Any<CancellationToken>()).Returns(replica);

        var primaryCollection = Substitute.For<IMongoCollection<JobState>>();
        primaryCollection.FindAsync(Arg.Any<FilterDefinition<JobState>>(), Arg.Any<FindOptions<JobState, JobState>>(), Arg.Any<CancellationToken>()).Returns(primary);
        primaryCollection.WithReadConcern(ReadConcern.Local).Returns(primaryCollection);
        _collection.WithReadPreference(ReadPreference.Primary).Returns(primaryCollection);
    }

    async Task Because() => _result = await _storage.GetJob(_firstJob.Id);

    [Fact] void should_find_the_job_that_exists_on_the_primary() => _result.AsT0.Id.ShouldEqual(_firstJob.Id);
}
