// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.MongoDB;
using Cratis.Choreography.Storage.MongoDB.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using JobStorageError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBJobsStorage;

[Collection(JobsClusterCollection.Name)]
public class when_a_shared_database_holds_jobs_from_before_namespaces_were_separated : Specification
{
    const string Scope = "scope";
    const string Owner = "first";
    const string Other = "second";

    readonly string _database = $"legacy-jobs-{Guid.NewGuid():N}";
    readonly JobId _jobId = JobId.New();
    readonly IMongoClient _client = new MongoClient(JobsClusterFixture.ConnectionString);
    IMongoCollection<BsonDocument> _legacyJobs;
    BsonDocument _before;
    BsonDocument _after;
    Catch<JobState, JobStorageError> _firstWithoutOwner;
    Catch<JobState, JobStorageError> _secondWithoutOwner;
    Catch<JobState, JobStorageError> _ownerJob;
    Catch<JobState, JobStorageError> _nonOwnerJob;

    async Task Establish()
    {
        var storage = await NewStorage(shared: false).GetForAsync(Scope, Owner);
        (await storage.Jobs.Save(_jobId, new JobState { Id = _jobId, Type = typeof(IntegrationJob), Status = JobStatus.Running })).RethrowError();
        _legacyJobs = _client.GetDatabase(_database).GetCollection<BsonDocument>(WellKnownCollectionNames.Jobs);
        _before = await _legacyJobs.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync();
    }

    async Task Because()
    {
        var withoutOwner = NewStorage(shared: true);
        _firstWithoutOwner = await Read(withoutOwner, Owner);
        _secondWithoutOwner = await Read(withoutOwner, Other);

        var withOwner = NewStorage(shared: true, new(Scope, Owner));
        _ownerJob = await Read(withOwner, Owner);
        _nonOwnerJob = await Read(withOwner, Other);
        _after = await _legacyJobs.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync();
    }

    [Fact] void should_hide_the_job_from_its_namespace_until_an_owner_is_configured() => _firstWithoutOwner.AsT1.ShouldEqual(JobStorageError.NotFound);

    [Fact] void should_hide_the_job_from_the_other_namespace_until_an_owner_is_configured() => _secondWithoutOwner.AsT1.ShouldEqual(JobStorageError.NotFound);

    [Fact] void should_give_the_owner_access_to_the_job() => _ownerJob.GetResult().Id.ShouldEqual(_jobId);

    [Fact] void should_keep_the_job_hidden_from_the_other_namespace() => _nonOwnerJob.AsT1.ShouldEqual(JobStorageError.NotFound);

    [Fact] void should_leave_the_legacy_document_unchanged() => _after.ShouldEqual(_before);

    Task Destroy() => _client.DropDatabaseAsync(_database, CancellationToken.None);

    async Task<Catch<JobState, JobStorageError>> Read(MongoDBJobsStorage storage, string @namespace) =>
        await (await storage.GetForAsync(Scope, @namespace)).Jobs.GetJob(_jobId);

    MongoDBJobsStorage NewStorage(bool shared, LegacyJobsOwner? legacyOwner = null)
    {
        var services = JobsClusterFixture.Shared.Services;
        var options = new MongoDBJobsStorageOptions
        {
            DatabaseNameResolver = (_, _) => _database,
            SeparateNamespacesInSharedDatabases = shared
        };
        if (shared)
        {
            options.SharedDatabases.Add(_database);
        }

        if (legacyOwner is not null)
        {
            options.LegacyJobsOwners.Add(_database.ToUpperInvariant(), legacyOwner);
        }

        return new(
            _client,
            services.GetRequiredService<IJobTypes>(),
            services.GetRequiredService<ICustomSerializers>(),
            Options.Create(options),
            NullLoggerFactory.Instance,
            services);
    }
}
