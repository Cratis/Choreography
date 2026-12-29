// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Servers;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage.when_asking_whether_a_job_is_gone;

public class and_the_current_primary_does_not_have_it : given.a_job_storage_on_a_cluster
{
    Catch<bool> _result;

    void Establish()
    {
        OnCluster(ClusterType.ReplicaSet, ServerType.ReplicaSetPrimary);
        ConfirmedReadAnswers();
    }

    async Task Because() => _result = await _storage.IsGone(_firstJob.Id);

    [Fact] void should_say_that_it_is_gone() => _result.Match(isGone => isGone, _ => false).ShouldBeTrue();
    [Fact] void should_not_wait_forever_for_a_majority() => _confirmedCollection.Received(1).FindAsync(
        Arg.Any<FilterDefinition<JobState>>(),
        Arg.Is<FindOptions<JobState, BsonDocument>>(options => options.MaxTime > TimeSpan.Zero),
        Arg.Any<CancellationToken>());
}
