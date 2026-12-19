// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.MongoDB;
using MongoDB.Driver;

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBNamespaceRecords;

[Collection(JobsClusterCollection.Name)]
public class when_several_processes_claim_the_owner_at_once : Specification
{
    const int Claims = 8;
    readonly string _scope = $"owner-{Guid.NewGuid():N}";
    readonly IMongoClient _client = new MongoClient(JobsClusterFixture.ConnectionString);
    DatabaseOwner[] _owners = [];
    DatabaseOwner? _stored;

    async Task Because()
    {
        var database = DatabaseNames.ForJobs(_scope, "shared");

        // Each claim uses its own client, as separate processes would.
        _owners = await Task.WhenAll(Enumerable.Range(0, Claims).Select(index =>
            new MongoDBNamespaceRecords(new MongoClient(JobsClusterFixture.ConnectionString).GetDatabase(database))
                .ClaimOwner(new DatabaseOwner(_scope, $"tenant-{index}"), CancellationToken.None)));
        _stored = await new MongoDBNamespaceRecords(_client.GetDatabase(database)).ReadOwner(CancellationToken.None);
    }

    [Fact] void should_give_every_claim_the_same_owner() => _owners.Distinct().Count().ShouldEqual(1);
    [Fact] void should_answer_with_the_stored_owner() => _owners[0].ShouldEqual(_stored);

    async Task Destroy() => await _client.DropDatabaseAsync(DatabaseNames.ForJobs(_scope, "shared"), CancellationToken.None);
}
