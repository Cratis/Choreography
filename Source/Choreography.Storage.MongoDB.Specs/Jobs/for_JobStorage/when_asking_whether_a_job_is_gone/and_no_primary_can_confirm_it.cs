// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Servers;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage.when_asking_whether_a_job_is_gone;

public class and_no_primary_can_confirm_it : given.a_job_storage_on_a_cluster
{
    Catch<bool> _result;

    void Establish()
    {
        OnCluster(ClusterType.ReplicaSet, ServerType.ReplicaSetPrimary);
        _confirmedCollection.FindAsync(
            Arg.Any<FilterDefinition<JobState>>(),
            Arg.Any<FindOptions<JobState, BsonDocument>>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromException<IAsyncCursor<BsonDocument>>(new TimeoutException("No majority")));
    }

    async Task Because() => _result = await _storage.IsGone(_firstJob.Id);

    [Fact] void should_not_answer() => _result.TryGetException(out _).ShouldBeTrue();
}
