// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStepStorage.when_listing_steps;

public class and_two_step_transitions_are_in_flight : Jobs.given.a_database
{
    readonly string _databaseName = $"in-flight-step-specs-{Guid.NewGuid():N}";
    readonly JobId _jobId = JobId.New();
    MongoClient _client;
    JobStepStorage _storage;
    Catch<IImmutableList<JobStepState>> _result;

    async Task Establish()
    {
        var port = int.TryParse(Environment.GetEnvironmentVariable("CRATIS_CHOREOGRAPHY_SPECS_MONGO_PORT"), out var localPort) ? localPort : 27017;
        _client = new(new MongoClientSettings { Server = new("127.0.0.1", port), ServerSelectionTimeout = TimeSpan.FromSeconds(5) });
        var database = _client.GetDatabase(_databaseName);
        _storage = new(database);
        await database.GetCollection<BsonDocument>(JobStepStorage.StepTransitionsCollectionName).InsertOneAsync(new BsonDocument
        {
            ["_id"] = new BsonBinaryData(_jobId.Value, GuidRepresentation.Standard),
            ["version"] = 2L,
            ["inFlight"] = 2
        });
    }

    async Task Because() => _result = await _storage.GetForExecution(_jobId, Guid.NewGuid());

    [Fact] void should_not_treat_an_unchanged_even_version_as_stable() => _result.TryGetException(out _).ShouldBeTrue();

    async Task Destroy()
    {
        if (_client is not null)
        {
            await _client.DropDatabaseAsync(_databaseName);
            _client.Dispose();
        }
    }
}
