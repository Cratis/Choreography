// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.MongoDB;
using MongoDB.Driver;

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBNamespaceRecords;

[Collection(JobsClusterCollection.Name)]
public class when_another_casing_of_the_database_records_a_namespace : Specification
{
    readonly string _scope = $"records-{Guid.NewGuid():N}";
    readonly IMongoClient _client = new MongoClient(JobsClusterFixture.ConnectionString);
    Exception? _error;

    async Task Establish() =>
        await new MongoDBNamespaceRecords(_client.GetDatabase(DatabaseNames.ForJobs(_scope, "Acme")))
            .Record(new NamespaceRecord(_scope, "Acme", Adopted: false), CancellationToken.None);

    async Task Because() => _error = await Record.ExceptionAsync(() =>
        new MongoDBNamespaceRecords(_client.GetDatabase(DatabaseNames.ForJobs(_scope, "acme")))
            .Record(new NamespaceRecord(_scope, "acme", Adopted: false), CancellationToken.None));

    [Fact] void should_report_the_database_as_spelled_differently() => _error.ShouldBeOfExactType<DatabaseSpelledDifferently>();

    async Task Destroy() => await _client.DropDatabaseAsync(DatabaseNames.ForJobs(_scope, "Acme"), CancellationToken.None);
}
