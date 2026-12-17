// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.MongoDB.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Represents a <see cref="IJobsStorage"/> implementation for MongoDB.
/// </summary>
/// <remarks>
/// Database names that differ only by case are one database in MongoDB, so they share one storage and a warning
/// is logged. A <see cref="MongoDBJobsStorageOptions.DatabaseNameResolver"/> can keep such namespaces apart by
/// returning names that differ by more than case.
/// </remarks>
/// <param name="client">The <see cref="IMongoClient"/> to resolve databases from.</param>
/// <param name="jobTypes"><see cref="IJobTypes"/> that knows about the job type associations.</param>
/// <param name="customSerializers"><see cref="ICustomSerializers"/> that registers the BSON serializers job state relies on.</param>
/// <param name="options"><see cref="MongoDBJobsStorageOptions"/> to use.</param>
public class MongoDBJobsStorage(
    IMongoClient client,
    IJobTypes jobTypes,
    ICustomSerializers customSerializers,
    IOptions<MongoDBJobsStorageOptions> options) : IJobsStorage
{
    readonly ConcurrentDictionary<string, JobsStorage> _storageByPair = new(StringComparer.Ordinal);
    readonly ConcurrentDictionary<string, Lazy<OpenedDatabase>> _storageByDatabase = new(StringComparer.OrdinalIgnoreCase);
    readonly ExistingDatabaseSpelling _spelling = new(TimeProvider.System);
    readonly ILoggerFactory _loggerFactory = NullLoggerFactory.Instance;
    readonly ILogger<MongoDBJobsStorage> _logger = NullLogger<MongoDBJobsStorage>.Instance;

    /// <summary>
    /// Initializes a new instance of the <see cref="MongoDBJobsStorage"/> class with logging.
    /// </summary>
    /// <param name="client">The MongoDB client.</param>
    /// <param name="jobTypes">The registered job types.</param>
    /// <param name="customSerializers">The custom BSON serializers.</param>
    /// <param name="options">The storage options.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    public MongoDBJobsStorage(
        IMongoClient client,
        IJobTypes jobTypes,
        ICustomSerializers customSerializers,
        IOptions<MongoDBJobsStorageOptions> options,
        ILoggerFactory loggerFactory)
        : this(client, jobTypes, customSerializers, options)
    {
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<MongoDBJobsStorage>();
    }

    /// <inheritdoc/>
    public JobsStorage GetFor(string scope, string @namespace)
    {
        var key = KeyHelper.Combine(scope, @namespace);
        if (_storageByPair.TryGetValue(key, out var storage))
        {
            return storage;
        }

        var databaseName = options.Value.DatabaseNameResolver?.Invoke(scope, @namespace)
            ?? DatabaseNames.ForJobs(scope, @namespace);
        var spelling = _spelling.For(client, databaseName);
        var cached = _storageByDatabase.GetOrAdd(spelling, static (name, owner) => new Lazy<OpenedDatabase>(() => owner.OpenDatabase(name)), this);
        var opened = GetOpenedDatabase(spelling, cached);

        if (_storageByPair.TryAdd(key, opened.Storage) && !string.Equals(databaseName, opened.Name, StringComparison.Ordinal))
        {
            _logger.SharesDatabaseByCase(scope, @namespace, opened.Name, databaseName);
        }

        return _storageByPair.GetValueOrDefault(key, opened.Storage);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Here the collections are recreated implicitly, so this only drops the cached handles.
    /// </remarks>
    public void Reset()
    {
        _storageByPair.Clear();
        _storageByDatabase.Clear();
    }

    OpenedDatabase GetOpenedDatabase(string spelling, Lazy<OpenedDatabase> cached)
    {
        try
        {
            return cached.Value;
        }
        catch
        {
            // A failed open must not permanently prevent later callers from trying again.
            _storageByDatabase.TryRemove(KeyValuePair.Create(spelling, cached));
            throw;
        }
    }

    OpenedDatabase OpenDatabase(string spelling)
    {
        // Conventions first: they decide the element names the class maps are built with, and the filters
        // this storage uses assume those names. Registering after a class map has been built is too late.
        ConventionPacks.EnsureRegistered();
        customSerializers.Register();
        var database = client.GetDatabase(spelling);
        var retry = new TransientRetry(
            options.Value.TransientRetryCount,
            options.Value.TransientRetryBaseDelay,
            TimeProvider.System,
            _loggerFactory.CreateLogger<TransientRetry>());
        var jobs = new Jobs.JobStorage(database, jobTypes, _loggerFactory.CreateLogger<Jobs.JobStorage>(), retry);
        var storage = new JobsStorage(
            jobs,
            new Jobs.JobStepStorage(database, retry))
        {
            StepPlans = new Jobs.JobStepPlanStorage(database, retry),
            StepDispatch = new Jobs.JobStepDispatchStorage(database, retry),
            StepEvidence = new Jobs.JobStepEvidenceStorage(database, retry),
            JobWindow = jobs
        };
        return new OpenedDatabase(spelling, storage);
    }

    sealed record OpenedDatabase(string Name, JobsStorage Storage);
}
