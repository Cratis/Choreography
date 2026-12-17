// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStepStorage.when_getting_unstamped_step_ids;

public class with_unloadable_step_types : Jobs.given.a_database
{
    readonly string _databaseName = $"choreography-unstamped-{Guid.NewGuid():N}";
    readonly JobId _jobId = JobId.New();
    readonly JobStepId _active = JobStepId.New();
    readonly JobStepId _failed = JobStepId.New();
    MongoClient? _client;
    IJobStepStorage _storage;
    Catch<IReadOnlyCollection<JobStepId>> _result;

    async Task Establish()
    {
        // A host with derived step states reads the runtime type from the BSON discriminator.
        BsonClassMap.LookupClassMap(typeof(KnownStepState));
        var port = int.TryParse(Environment.GetEnvironmentVariable("CRATIS_CHOREOGRAPHY_SPECS_MONGO_PORT"), out var localPort) ? localPort : 27017;
        _client = new(new MongoClientSettings { Server = new("127.0.0.1", port), ServerSelectionTimeout = TimeSpan.FromSeconds(5) });
        var database = _client.GetDatabase(_databaseName);
        _storage = new JobStepStorage(database);
        var active = database.GetCollection<BsonDocument>(WellKnownCollectionNames.JobSteps);
        var failed = database.GetCollection<BsonDocument>(WellKnownCollectionNames.FailedJobSteps);

        await active.InsertManyAsync([
            Step(_jobId, _active, JobStepStatus.Running, null),
            Step(_jobId, JobStepId.New(), JobStepStatus.Running, new BsonBinaryData(Guid.NewGuid(), GuidRepresentation.Standard)),
            Step(JobId.New(), JobStepId.New(), JobStepStatus.Running, null)]);
        await failed.InsertOneAsync(Step(_jobId, _failed, JobStepStatus.Failed, BsonNull.Value));
    }

    async Task Because()
    {
        _result = await _storage.GetUnstampedStepIds(_jobId);
        _result.RethrowError();
    }

    async Task Destroy()
    {
        if (_client is not null)
        {
            await _client.DropDatabaseAsync(_databaseName);
            _client.Dispose();
        }
    }

    [Fact] void should_return_only_the_jobs_unstamped_step_ids() => _result.AsT0.ShouldContainOnly(_active, _failed);

    static BsonDocument Step(JobId jobId, JobStepId stepId, JobStepStatus status, BsonValue? stamp)
    {
        var row = new JobStepState { Id = new(jobId, stepId), Type = new JobStepType("RemovedStep, RemovedAssembly"), Status = status }.ToBsonDocument();
        row["_t"] = "RemovedStepState";
        if (stamp is null)
        {
            row.Remove("executionStamp");
        }
        else
        {
            row["executionStamp"] = stamp;
        }

        return row;
    }

    sealed class KnownStepState : JobStepState;
}
