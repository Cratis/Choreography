// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.MongoDB;
using MongoDB.Driver;

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBNamespaceRecords;

[Collection(JobsClusterCollection.Name)]
public class when_a_namespace_is_recorded_twice : Specification
{
    readonly string _scope = $"records-{Guid.NewGuid():N}";
    readonly IMongoClient _client = new MongoClient(JobsClusterFixture.ConnectionString);
    MongoDBNamespaceRecords _records;
    Exception? _error;
    IReadOnlyList<NamespaceRecord> _stored = [];

    async Task Establish()
    {
        _records = new(_client.GetDatabase(DatabaseNames.ForJobs(_scope, "Acme")));
        await _records.Record(new NamespaceRecord(_scope, "Acme", Adopted: true), CancellationToken.None);
    }

    async Task Because()
    {
        _error = await Record.ExceptionAsync(() => _records.Record(new NamespaceRecord(_scope, "Acme", Adopted: false), CancellationToken.None));
        _stored = await _records.ReadAll(CancellationToken.None);
    }

    [Fact] void should_not_fail() => _error.ShouldBeNull();

    [Fact] void should_keep_the_first_record() => _stored.ShouldContainOnly(new NamespaceRecord(_scope, "Acme", Adopted: true));

    async Task Destroy() => await _client.DropDatabaseAsync(DatabaseNames.ForJobs(_scope, "Acme"), CancellationToken.None);
}
