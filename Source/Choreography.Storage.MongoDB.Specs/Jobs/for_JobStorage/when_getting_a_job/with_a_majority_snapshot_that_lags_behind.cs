// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Driver;
using JobError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage.when_getting_a_job;

public class with_a_majority_snapshot_that_lags_behind : given.a_job_storage
{
    Catch<JobState, JobError> _result;

    void Establish()
    {
        var snapshot = Substitute.For<IAsyncCursor<JobState>>();
        var latest = Substitute.For<IAsyncCursor<JobState>>();
        latest.MoveNextAsync(Arg.Any<CancellationToken>()).Returns(true, false);
        latest.Current.Returns([_firstJob]);
        _collection.FindAsync(Arg.Any<FilterDefinition<JobState>>(), Arg.Any<FindOptions<JobState, JobState>>(), Arg.Any<CancellationToken>()).Returns(snapshot);

        var localCollection = Substitute.For<IMongoCollection<JobState>>();
        localCollection.FindAsync(Arg.Any<FilterDefinition<JobState>>(), Arg.Any<FindOptions<JobState, JobState>>(), Arg.Any<CancellationToken>()).Returns(latest);
        _collection.WithReadConcern(ReadConcern.Local).Returns(localCollection);
    }

    async Task Because() => _result = await _storage.GetJob(_firstJob.Id);

    [Fact] void should_find_the_job_that_was_just_saved() => _result.Match(job => job.Id == _firstJob.Id, _ => false, _ => false).ShouldBeTrue();
}
