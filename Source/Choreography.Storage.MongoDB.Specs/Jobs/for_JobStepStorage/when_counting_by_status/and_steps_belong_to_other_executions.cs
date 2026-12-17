// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStepStorage.when_counting_by_status;

public class and_steps_belong_to_other_executions : Specification
{
    readonly string _databaseName = $"choreography-step-count-specs-{Guid.NewGuid():N}";
    readonly JobId _jobId = JobId.New();
    readonly Guid _execution = Guid.NewGuid();
    MongoClient? _client;
    JobStepStorage _storage;

    async Task Establish()
    {
        var port = int.TryParse(Environment.GetEnvironmentVariable("CRATIS_CHOREOGRAPHY_SPECS_MONGO_PORT"), out var localPort) ? localPort : 27017;
        _client = new(new MongoClientSettings { Server = new("127.0.0.1", port), ServerSelectionTimeout = TimeSpan.FromSeconds(5) });
        var database = _client.GetDatabase(_databaseName);
        _storage = new(database);
        var earlier = Guid.NewGuid();
        await Save(JobStepStatus.Running, _execution);
        await Save(JobStepStatus.CompletedWithFailure, _execution);
        await Save(JobStepStatus.Running, earlier);
        await Save(JobStepStatus.CompletedWithFailure, earlier);
        var missingStampId = await Save(JobStepStatus.Failed, earlier);
        var rows = database.GetCollection<BsonDocument>(WellKnownCollectionNames.FailedJobSteps);
        var result = await rows.UpdateOneAsync(
            new BsonDocument("_id.jobStepId", new BsonBinaryData(missingStampId.Value, GuidRepresentation.Standard)),
            Builders<BsonDocument>.Update.Unset("executionStamp"));
        result.ModifiedCount.ShouldEqual(1L);
    }

    async Task Destroy()
    {
        if (_client is not null)
        {
            await _client.DropDatabaseAsync(_databaseName);
            _client.Dispose();
        }
    }

    [Fact]
    async Task should_count_only_current_and_unstamped_steps_across_both_collections() =>
        (await _storage.CountByStatus(_jobId, _execution)).AsT0.ShouldContainOnly(new Dictionary<JobStepStatus, int>
        {
            [JobStepStatus.Running] = 1,
            [JobStepStatus.CompletedWithFailure] = 1,
            [JobStepStatus.Failed] = 1
        });

    [Fact]
    async Task should_count_all_steps_when_no_execution_is_given() =>
        (await _storage.CountByStatus(_jobId, null)).AsT0.ShouldContainOnly(new Dictionary<JobStepStatus, int>
        {
            [JobStepStatus.Running] = 2,
            [JobStepStatus.CompletedWithFailure] = 2,
            [JobStepStatus.Failed] = 1
        });

    async Task<JobStepId> Save(JobStepStatus status, Guid execution)
    {
        var id = JobStepId.New();
        var step = new JobStepState { Id = new(_jobId, id), Type = typeof(IJobStep), Status = status, ExecutionStamp = execution };
        (await _storage.Save(_jobId, id, step)).RethrowError();
        return id;
    }
}
