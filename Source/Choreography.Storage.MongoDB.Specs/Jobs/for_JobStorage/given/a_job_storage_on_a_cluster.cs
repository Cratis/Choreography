// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Net;
using Cratis.Choreography.Storage.Jobs;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Servers;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage.given;

public class a_job_storage_on_a_cluster : a_job_storage
{
    protected IMongoCollection<JobState> _confirmedCollection;

    void Establish()
    {
        _confirmedCollection = Substitute.For<IMongoCollection<JobState>>();
        _collection.WithReadConcern(ReadConcern.Linearizable).Returns(_confirmedCollection);
        _collection.WithReadConcern(ReadConcern.Local).Returns(_collection);
        WithDocuments([]);
    }

    protected void OnCluster(ClusterType type, ServerType server)
    {
        var id = new ClusterId();
        var endPoint = new DnsEndPoint("localhost", 27017);
        var description = new ClusterDescription(id, false, null, type, [new ServerDescription(new ServerId(id, endPoint), endPoint, type: server)]);
        _database.Client.Cluster.Description.Returns(description);
    }

    protected void ConfirmedReadAnswers(params BsonDocument[] documents) => _confirmedCollection.FindAsync(
        Arg.Any<FilterDefinition<JobState>>(),
        Arg.Any<FindOptions<JobState, BsonDocument>>(),
        Arg.Any<CancellationToken>()).Returns(_ => Cursor(documents));
}
