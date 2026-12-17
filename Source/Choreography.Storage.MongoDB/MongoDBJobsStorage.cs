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
/// Database names that differ only by ASCII letter case are one database in MongoDB, so they share one storage and a
/// warning is logged. A <see cref="MongoDBJobsStorageOptions.DatabaseNameResolver"/> can keep such namespaces apart by
/// returning distinct database names. When the existing database identifies a stable spelling for the namespace, jobs
/// use that spelling for their keys.
/// </remarks>
/// <param name="client">The <see cref="IMongoClient"/> to resolve databases from.</param>
/// <param name="jobTypes"><see cref="IJobTypes"/> that knows about the job type associations.</param>
/// <param name="customSerializers"><see cref="ICustomSerializers"/> that registers the BSON serializers job state relies on.</param>
/// <param name="options"><see cref="MongoDBJobsStorageOptions"/> to use.</param>
public class MongoDBJobsStorage(
    IMongoClient client,
    IJobTypes jobTypes,
    ICustomSerializers customSerializers,
    IOptions<MongoDBJobsStorageOptions> options) : IJobsStorage, ICanonicalNamespaces
{
    readonly ILoggerFactory _loggerFactory = NullLoggerFactory.Instance;
    readonly ILogger<MongoDBJobsStorage> _logger = NullLogger<MongoDBJobsStorage>.Instance;
    Caches _caches = new();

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
        // One snapshot per call: a concurrent Reset swaps all caches at once and never mixes old and new state.
        var caches = Volatile.Read(ref _caches);
        var key = (scope, @namespace);
        if (caches.StorageByPair.TryGetValue(key, out var storage))
        {
            return storage;
        }

        var databaseName = ResolveDatabaseName(scope, @namespace);
        var spelling = caches.Spelling.For(client, databaseName);
        var cached = caches.StorageByDatabase.GetOrAdd(spelling, static (name, owner) => new Lazy<OpenedDatabase>(() => owner.OpenDatabase(name)), this);
        var opened = GetOpenedDatabase(caches, spelling, cached);

        if (caches.StorageByPair.TryAdd(key, opened.Storage) && !string.Equals(databaseName, opened.Name, StringComparison.Ordinal))
        {
            _logger.SharesDatabaseByCase(scope, @namespace, opened.Name, databaseName);
        }

        return caches.StorageByPair.GetValueOrDefault(key, opened.Storage);
    }

    /// <inheritdoc/>
    public string GetCanonicalNamespace(string scope, string @namespace)
    {
        if (string.IsNullOrEmpty(scope) || string.IsNullOrEmpty(@namespace))
        {
            return @namespace;
        }

        var caches = Volatile.Read(ref _caches);
        var key = (scope, @namespace);
        if (caches.CanonicalByPair.TryGetValue(key, out var spelling))
        {
            return spelling;
        }

        var requested = ResolveDatabaseName(scope, @namespace);
        var existing = caches.Spelling.For(client, requested);
        if (string.Equals(existing, requested, StringComparison.Ordinal))
        {
            // A missing database also returns the requested name. Check again after the listing's backoff.
            return @namespace;
        }

        var candidate = NamespaceInDatabaseName(@namespace, requested, existing);
        if (string.Equals(candidate, @namespace, StringComparison.Ordinal))
        {
            return caches.CanonicalByPair.GetOrAdd(key, @namespace);
        }

        return IsStableSpelling(scope, candidate, existing) switch
        {
            true => caches.CanonicalByPair.GetOrAdd(key, candidate),
            false => caches.CanonicalByPair.GetOrAdd(key, @namespace),
            null => @namespace
        };
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Here the collections are recreated implicitly, so this only drops the cached handles and the known database
    /// spellings. A database dropped and created again in another casing is then found under its new spelling.
    /// </remarks>
    public void Reset() => Volatile.Write(ref _caches, new Caches());

    static OpenedDatabase GetOpenedDatabase(Caches caches, string spelling, Lazy<OpenedDatabase> cached)
    {
        try
        {
            return cached.Value;
        }
        catch
        {
            // A failed open must not permanently prevent later callers from trying again.
            caches.StorageByDatabase.TryRemove(KeyValuePair.Create(spelling, cached));
            throw;
        }
    }

    static string NamespaceInDatabaseName(string @namespace, string requested, string existing)
    {
        var at = requested.LastIndexOf(@namespace, StringComparison.Ordinal);
        if (at < 0 || existing.Length != requested.Length)
        {
            return @namespace;
        }

        var candidate = existing.Substring(at, @namespace.Length);
        return DatabaseNameComparer.Instance.Equals(candidate, @namespace) ? candidate : @namespace;
    }

    string ResolveDatabaseName(string scope, string @namespace) =>
        options.Value.DatabaseNameResolver?.Invoke(scope, @namespace) ?? DatabaseNames.ForJobs(scope, @namespace);

    bool? IsStableSpelling(string scope, string candidate, string existing)
    {
        string requested;
        try
        {
            requested = ResolveDatabaseName(scope, candidate);
        }
        catch (Exception)
        {
            // A custom resolver may reject a spelling the caller did not ask for. Retry on the next lookup.
            return null;
        }

        return DatabaseNameComparer.Instance.Equals(requested, existing) &&
            string.Equals(NamespaceInDatabaseName(candidate, requested, existing), candidate, StringComparison.Ordinal);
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

    sealed class Caches
    {
        /// <summary>
        /// Gets the storage per pair. Keyed by the pair itself: a combined string key lets ("org#west", "acme") and
        /// ("org", "west#acme") collide.
        /// </summary>
        public ConcurrentDictionary<(string Scope, string Namespace), JobsStorage> StorageByPair { get; } = new();

        /// <summary>
        /// Gets the namespace spellings determined from existing databases, keyed by the original scope and namespace.
        /// </summary>
        public ConcurrentDictionary<(string Scope, string Namespace), string> CanonicalByPair { get; } = new();

        public ConcurrentDictionary<string, Lazy<OpenedDatabase>> StorageByDatabase { get; } = new(DatabaseNameComparer.Instance);

        public ExistingDatabaseSpelling Spelling { get; } = new(TimeProvider.System);
    }
}
