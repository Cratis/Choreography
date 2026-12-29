// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Servers;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage.when_asking_whether_a_job_is_gone;

public class over_a_direct_connection_to_a_replica_set_member : given.a_job_storage_on_a_cluster
{
    Catch<bool> _result;

    void Establish()
    {
        OnCluster(ClusterType.Standalone, ServerType.ReplicaSetPrimary);
        ConfirmedReadAnswers(new BsonDocument("_id", "job"));
    }

    async Task Because() => _result = await _storage.IsGone(_firstJob.Id);

    [Fact] void should_not_trust_a_local_read() => _result.Match(isGone => isGone, _ => true).ShouldBeFalse();
}
