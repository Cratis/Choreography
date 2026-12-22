// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.MongoDB.Serialization;
using Cratis.Choreography.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Represents a <see cref="IJobsStorage"/> implementation for MongoDB.
/// </summary>
/// <remarks>
/// Database names that differ only by ASCII letter case are one database in MongoDB. When the host registers
/// <see cref="ITenancy"/>, each jobs database has one owning namespace and a namespace of another tenant is refused,
/// unless the database is listed in <see cref="MongoDBJobsStorageOptions.SharedDatabases"/>.
/// A <see cref="MongoDBJobsStorageOptions.DatabaseNameResolver"/> can keep such namespaces apart by returning
/// distinct database names. When the existing database identifies a stable spelling for the namespace, jobs use
/// that spelling for their keys.
/// </remarks>
/// <param name="client">The <see cref="IMongoClient"/> to resolve databases from.</param>
/// <param name="jobTypes"><see cref="IJobTypes"/> that knows about the job type associations.</param>
/// <param name="customSerializers"><see cref="ICustomSerializers"/> that registers the BSON serializers job state relies on.</param>
/// <param name="options"><see cref="MongoDBJobsStorageOptions"/> to use.</param>
public class MongoDBJobsStorage(
    IMongoClient client,
    IJobTypes jobTypes,
    ICustomSerializers customSerializers,
    IOptions<MongoDBJobsStorageOptions> options) : IJobsStorage, ICanonicalNamespaces, IAsyncJobsStorage
{
    /// <summary>
    /// The number of spelling lookups for one claim. Another process creating the database under another spelling
    /// raises MongoDB's case refusal before the database is listed, so the spelling is looked up again a few times
    /// before the refusal reaches the caller.
    /// </summary>
    const int SpellingAttempts = 5;
    static readonly TimeSpan _spellingRetryDelay = TimeSpan.FromMilliseconds(50);
    static readonly ConditionalWeakTable<ICluster, LegacyJobsDiagnostics> _legacyJobsDiagnostics = new();

    readonly ILoggerFactory _loggerFactory = NullLoggerFactory.Instance;
    readonly ILogger<MongoDBJobsStorage> _logger = NullLogger<MongoDBJobsStorage>.Instance;
    readonly IServiceProvider? _services;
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

    /// <summary>
    /// Initializes a new instance of the <see cref="MongoDBJobsStorage"/> class with logging and optional tenancy.
    /// </summary>
    /// <param name="client">The MongoDB client.</param>
    /// <param name="jobTypes">The registered job types.</param>
    /// <param name="customSerializers">The custom BSON serializers.</param>
    /// <param name="options">The storage options.</param>
    /// <param name="loggerFactory">The logger factory.</param>
    /// <param name="services">The host services containing any tenant resolver.</param>
    public MongoDBJobsStorage(
        IMongoClient client,
        IJobTypes jobTypes,
        ICustomSerializers customSerializers,
        IOptions<MongoDBJobsStorageOptions> options,
        ILoggerFactory loggerFactory,
        IServiceProvider services)
        : this(client, jobTypes, customSerializers, options, loggerFactory)
    {
        _services = services;
    }

    /// <summary>
    /// Gets the namespace record store for the opened database.
    /// </summary>
    internal Func<IMongoDatabase, INamespaceRecords> NamespaceRecordsFor { get; init; } = database => new MongoDBNamespaceRecords(database);

    bool SeparatesNamespaces => options.Value.SeparateNamespacesInSharedDatabases;

    IDictionary<string, LegacyJobsOwner> LegacyJobsOwners => options.Value.LegacyJobsOwners;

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

        // Keep the synchronous contract without scheduling any of the cold resolution on a grain thread.
        return Task.Run(() => GetForAsync(caches, key, CancellationToken.None).AsTask()).GetAwaiter().GetResult();
    }

    /// <inheritdoc/>
    /// <exception cref="NamespaceCollisionRefused">The namespace would create a new collision with another tenant.</exception>
    public ValueTask<JobsStorage> GetForAsync(string scope, string @namespace, CancellationToken cancellationToken = default) =>
        GetForAsync(Volatile.Read(ref _caches), (scope, @namespace), cancellationToken);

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

    bool IsShared(string database) => options.Value.SharedDatabases.Contains(database, DatabaseNameComparer.Instance);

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

    async ValueTask<JobsStorage> GetForAsync(Caches caches, (string Scope, string Namespace) key, CancellationToken cancellationToken)
    {
        if (caches.StorageByPair.TryGetValue(key, out var storage))
        {
            return storage;
        }

        var databaseName = ResolveDatabaseName(key.Scope, key.Namespace);
        var claim = new NamespaceClaim(key, databaseName);
        var claims = caches.ClaimsByDatabase.GetOrAdd(databaseName, static (_, owner) => new DatabaseClaims(owner), this);
        await claims.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (caches.StorageByPair.TryGetValue(key, out storage))
            {
                return storage;
            }

            return await ClaimDatabase(caches, claims, claim, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            claims.Gate.Release();
        }
    }

    async ValueTask<JobsStorage> ClaimDatabase(Caches caches, DatabaseClaims claims, NamespaceClaim claim, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            // Resolve inside the claim gate so no waiting caller can reopen a discarded fallback handle.
            var spelling = await caches.Spelling.ForAsync(client, claim.RequestedName, cancellationToken).ConfigureAwait(false);
            var cached = caches.StorageByDatabase.GetOrAdd(spelling, static (name, owner) => new Lazy<OpenedDatabase>(() => owner.OpenDatabase(name)), this);
            var opened = GetOpenedDatabase(caches, spelling, cached);
            try
            {
                var names = await claims.ClaimNamespace(claim, opened, cancellationToken).ConfigureAwait(false);
                var storage = opened.StorageFor(names, claim.Key);
                caches.Spelling.Pin(opened.Name);
                return caches.StorageByPair.GetOrAdd(claim.Key, storage);
            }
            catch (DatabaseSpelledDifferently refused)
            {
                caches.StorageByDatabase.TryRemove(KeyValuePair.Create(spelling, cached));
                claims.DiscardRecords();
                caches.Spelling.Forget(claim.RequestedName);
                if (attempt + 1 >= SpellingAttempts)
                {
                    // The internal signal must not reach callers: surface MongoDB's own refusal, as before the claim.
                    ExceptionDispatchInfo.Throw(refused.InnerException!);
                }

                if (attempt > 0)
                {
                    await Task.Delay(_spellingRetryDelay * attempt, cancellationToken).ConfigureAwait(false);
                }
            }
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
        return new OpenedDatabase(spelling, database, retry, this);
    }

    JobsStorage BuildStorage(IMongoDatabase database, TransientRetry retry, JobsCollectionNames names)
    {
        var jobs = new Jobs.JobStorage(database, jobTypes, _loggerFactory.CreateLogger<Jobs.JobStorage>(), retry) { Names = names };
        return new JobsStorage(jobs, new Jobs.JobStepStorage(database, retry) { Names = names })
        {
            StepPlans = new Jobs.JobStepPlanStorage(database, retry) { Names = names },
            StepDispatch = new Jobs.JobStepDispatchStorage(database, retry) { Names = names },
            StepEvidence = new Jobs.JobStepEvidenceStorage(database, retry) { Names = names },
            JobWindow = jobs
        };
    }

    LegacyJobsDiagnostics Diagnostics() => _legacyJobsDiagnostics.GetValue(client.Cluster, static _ => new());

    readonly record struct NamespaceClaim((string Scope, string Namespace) Key, string RequestedName);

    sealed class OpenedDatabase(string name, IMongoDatabase database, TransientRetry retry, MongoDBJobsStorage owner)
    {
        readonly ConcurrentDictionary<JobsCollectionNames, Lazy<JobsStorage>> _storageByNames = new();

        public string Name => name;

        public IMongoDatabase Database => database;

        public JobsStorage StorageFor(JobsCollectionNames names, (string Scope, string Namespace) key)
        {
            var storage = _storageByNames.GetOrAdd(
                names,
                static (collectionNames, args) => new Lazy<JobsStorage>(() => args.Database.BuildPartition(collectionNames, args.Key)),
                (Database: this, Key: key));
            try
            {
                return storage.Value;
            }
            catch
            {
                _storageByNames.TryRemove(KeyValuePair.Create(names, storage));
                throw;
            }
        }

        JobsStorage BuildPartition(JobsCollectionNames names, (string Scope, string Namespace) key)
        {
            var storage = owner.BuildStorage(database, retry, names);
            if (names.Suffix.Length > 0)
            {
                owner._logger.UsesNamespaceCollections(key.Scope, key.Namespace, name, names.Suffix);
            }

            return storage;
        }
    }

    [SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The semaphore never allocates its optional wait handle.")]
    sealed class DatabaseClaims(MongoDBJobsStorage owner)
    {
        INamespaceRecords? _records;

        public SemaphoreSlim Gate { get; } = new(1, 1);

        public void DiscardRecords() => _records = null;

        public async Task<JobsCollectionNames> ClaimNamespace(NamespaceClaim claim, OpenedDatabase opened, CancellationToken cancellationToken)
        {
            var store = _records ??= owner.NamespaceRecordsFor(opened.Database);
            var tenancy = owner._services?.GetService<ITenancy>();
            var shared = owner.IsShared(opened.Name);
            var target = new ClaimTarget(store, opened.Name, shared, shared && owner.SeparatesNamespaces);
            await RecordNamespace(claim, target, tenancy, cancellationToken).ConfigureAwait(false);
            return target.Separate
                ? await CollectionsForSharedDatabase(claim, target, tenancy, cancellationToken).ConfigureAwait(false)
                : JobsCollectionNames.Default;
        }

        static async Task<IReadOnlyList<NamespaceRecord>> ReadOrClaim(INamespaceRecords store, (string Scope, string Namespace) key, CancellationToken cancellationToken)
        {
            var records = await store.ReadAll(cancellationToken).ConfigureAwait(false);
            if (records.Count > 0)
            {
                return records;
            }

            var adopted = await store.HoldsJobs(WellKnownCollectionNames.Jobs, cancellationToken).ConfigureAwait(false);
            await store.Record(new NamespaceRecord(key.Scope, key.Namespace, adopted), cancellationToken).ConfigureAwait(false);

            // Another process may also have claimed the database before this insert was visible to it.
            return await store.ReadAll(cancellationToken).ConfigureAwait(false);
        }

        static DatabaseOwner ClaimantOrSpelled(NamespaceClaim claim, string database)
        {
            if (string.Equals(claim.RequestedName, database, StringComparison.Ordinal))
            {
                return new(claim.Key.Scope, claim.Key.Namespace);
            }

            // The database was created under another spelling of this namespace (for example 'Acme' for 'acme').
            return new(claim.Key.Scope, NamespaceInDatabaseName(claim.Key.Namespace, claim.RequestedName, database));
        }

        static (string Scope, string Namespace) EffectiveKey(NamespaceClaim claim, string database, ITenancy? tenancy)
        {
            var (scope, @namespace) = claim.Key;
            var candidate = string.IsNullOrEmpty(@namespace) ? @namespace : ClaimantOrSpelled(claim, database).Namespace;
            var sameTenant = candidate == @namespace || tenancy is null ||
                string.Equals(tenancy.TenantFor(scope, candidate), tenancy.TenantFor(scope, @namespace), StringComparison.Ordinal);
            return (scope ?? string.Empty, (sameTenant ? candidate : @namespace) ?? string.Empty);
        }

        static async Task<bool> ShouldLogJobsIn(
            ClaimTarget target, JobsCollectionNames names, ConcurrentDictionary<string, byte> logged, CancellationToken cancellationToken) =>
            !logged.ContainsKey(target.Name) &&
            await target.Store.HoldsJobs(names.Jobs, cancellationToken).ConfigureAwait(false) &&
            logged.TryAdd(target.Name, 0);

        async Task<JobsCollectionNames> CollectionsForSharedDatabase(
            NamespaceClaim claim, ClaimTarget target, ITenancy? tenancy, CancellationToken cancellationToken)
        {
            var key = EffectiveKey(claim, target.Name, tenancy);
            var names = JobsCollectionNames.For(key.Scope, key.Namespace);
            var diagnostics = owner.Diagnostics();
            if (owner.LegacyJobsOwners.TryGetValue(target.Name, out var legacyOwner) &&
                MatchesLegacyOwner(legacyOwner, claim, target.Name, tenancy, key))
            {
                if (await ShouldLogJobsIn(target, names, diagnostics.Superseded, cancellationToken).ConfigureAwait(false))
                {
                    owner._logger.HidesSeparateJobsFromLegacyOwner(key.Scope, key.Namespace, target.Name, names.Jobs);
                }

                return JobsCollectionNames.Default;
            }

            await LogUnavailableDefaultJobs(target, diagnostics, legacyOwner, cancellationToken).ConfigureAwait(false);
            return names;
        }

        async Task LogUnavailableDefaultJobs(
            ClaimTarget target, LegacyJobsDiagnostics diagnostics, LegacyJobsOwner? legacyOwner, CancellationToken cancellationToken)
        {
            var logged = legacyOwner is null ? diagnostics.Unassigned : diagnostics.Assigned;
            if (!await ShouldLogJobsIn(target, JobsCollectionNames.Default, logged, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            if (legacyOwner is null)
            {
                owner._logger.HidesJobsWithoutNamespace(target.Name);
            }
            else
            {
                owner._logger.KeepsJobsForLegacyOwner(legacyOwner.Scope, legacyOwner.Namespace, target.Name);
            }
        }

        bool MatchesLegacyOwner(
            LegacyJobsOwner legacyOwner, NamespaceClaim claim, string database, ITenancy? tenancy, (string Scope, string Namespace) effectiveKey)
        {
            if ((legacyOwner.Scope ?? string.Empty) != effectiveKey.Scope)
            {
                return false;
            }

            var @namespace = legacyOwner.Namespace ?? string.Empty;
            if (@namespace == (claim.Key.Namespace ?? string.Empty))
            {
                return true;
            }

            string requested;
            try
            {
                requested = owner.ResolveDatabaseName(claim.Key.Scope, @namespace);
            }
            catch (Exception)
            {
                // A custom resolver may reject the configured namespace. It cannot claim these collections.
                return false;
            }

            return DatabaseNameComparer.Instance.Equals(requested, database) &&
                EffectiveKey(new((claim.Key.Scope, @namespace), requested), database, tenancy) == effectiveKey;
        }

        async Task RecordNamespace(
            NamespaceClaim claim, ClaimTarget target, ITenancy? tenancy, CancellationToken cancellationToken)
        {
            var (store, database, shared, separate) = target;
            var key = claim.Key;
            if (tenancy is null)
            {
                await ReadOrClaim(store, key, cancellationToken).ConfigureAwait(false);
                WarnIfShared(claim, database);
                return;
            }

            var tenant = tenancy.TenantFor(key.Scope, key.Namespace);
            var databaseOwner = await OwnerOf(store, claim, database, tenancy, tenant, cancellationToken).ConfigureAwait(false);
            if ((databaseOwner.Scope, databaseOwner.Namespace) == key ||
                string.Equals(tenancy.TenantFor(databaseOwner.Scope, databaseOwner.Namespace), tenant, StringComparison.Ordinal))
            {
                await store.Record(new NamespaceRecord(key.Scope, key.Namespace, Adopted: false), cancellationToken).ConfigureAwait(false);
                WarnIfShared(claim, database);
                return;
            }

            if (!shared)
            {
                throw new NamespaceCollisionRefused(key.Scope, key.Namespace, databaseOwner.Scope, databaseOwner.Namespace, database, claim.RequestedName);
            }

            await store.Record(new NamespaceRecord(key.Scope, key.Namespace, Adopted: true), cancellationToken).ConfigureAwait(false);
            if (separate)
            {
                owner._logger.SeparatesCollidingNamespaces(key.Scope, key.Namespace, databaseOwner.Scope, databaseOwner.Namespace, database);
            }
            else
            {
                owner._logger.ServesCollidingNamespaces(key.Scope, key.Namespace, databaseOwner.Scope, databaseOwner.Namespace, database);
            }
        }

        /// <summary>
        /// Finds the namespace that owns the database, recording it on the first claim.
        /// </summary>
        /// <remarks>
        /// Without a recorded owner, the namespaces recorded before owners existed decide. A namespace recorded as the
        /// claimant of an empty database comes first; when several of one tenant were recorded, the one whose own database
        /// name is the database's exact spelling. Then a namespace recorded for a database that already held jobs, with
        /// that exact spelling. Then the claiming namespace when its database name is that spelling, and finally the
        /// namespace as it is spelled inside the database name. When earlier claimants of different tenants were recorded,
        /// no owner is recorded and every claimant is refused unless the database is shared.
        /// </remarks>
        /// <param name="store">The namespace records of the database.</param>
        /// <param name="claim">The claim being decided.</param>
        /// <param name="database">The database name as it exists.</param>
        /// <param name="tenancy">The host's <see cref="ITenancy"/>.</param>
        /// <param name="tenant">The claiming namespace's tenant, or <see langword="null"/> when it names none.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The owner of the database.</returns>
        async Task<DatabaseOwner> OwnerOf(INamespaceRecords store, NamespaceClaim claim, string database, ITenancy tenancy, string? tenant, CancellationToken cancellationToken)
        {
            var recorded = await store.ReadOwner(cancellationToken).ConfigureAwait(false);
            if (recorded is not null)
            {
                return recorded;
            }

            var records = await store.ReadAll(cancellationToken).ConfigureAwait(false);
            var claimants = records.Where(record => !record.Adopted).ToList();
            var claimantTenants = claimants.Select(record => tenancy.TenantFor(record.Scope, record.Namespace)).Distinct(StringComparer.Ordinal).ToList();
            if (claimantTenants.Count > 1)
            {
                // Earlier claims of different tenants raced on the empty database, and which of them wrote jobs is
                // unknown, even for the one spelled like the database. Fail closed without recording an owner,
                // naming an earlier claimant of another tenant.
                var other = claimants.First(record => !string.Equals(tenancy.TenantFor(record.Scope, record.Namespace), tenant, StringComparison.Ordinal));
                return new(other.Scope, other.Namespace);
            }

            var candidate = OwnerAmong(claimants, database);
            if (candidate is null && claimants.Count > 0)
            {
                candidate = new(claimants[0].Scope, claimants[0].Namespace);
            }

            candidate ??= OwnerAmong(records, database) ?? ClaimantOrSpelled(claim, database);

            // The first owner written wins across processes; a losing claim reads the winner back.
            return await store.ClaimOwner(candidate, cancellationToken).ConfigureAwait(false);
        }

        DatabaseOwner? OwnerAmong(IEnumerable<NamespaceRecord> records, string database)
        {
            var match = records.FirstOrDefault(record => ResolvesExactlyTo(record.Scope, record.Namespace, database));
            return match is null ? null : new(match.Scope, match.Namespace);
        }

        bool ResolvesExactlyTo(string scope, string @namespace, string database)
        {
            try
            {
                return string.Equals(owner.ResolveDatabaseName(scope, @namespace), database, StringComparison.Ordinal);
            }
            catch (Exception)
            {
                // A custom resolver may reject a recorded namespace; it then cannot be the owner of this spelling.
                return false;
            }
        }

        void WarnIfShared(NamespaceClaim claim, string database)
        {
            if (!string.Equals(claim.RequestedName, database, StringComparison.Ordinal))
            {
                owner._logger.SharesDatabaseByCase(claim.Key.Scope, claim.Key.Namespace, database, claim.RequestedName);
            }
        }

        readonly record struct ClaimTarget(INamespaceRecords Store, string Name, bool Shared, bool Separate);
    }

    sealed class LegacyJobsDiagnostics
    {
        public ConcurrentDictionary<string, byte> Unassigned { get; } = new(DatabaseNameComparer.Instance);

        public ConcurrentDictionary<string, byte> Superseded { get; } = new(DatabaseNameComparer.Instance);

        public ConcurrentDictionary<string, byte> Assigned { get; } = new(DatabaseNameComparer.Instance);
    }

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

        public ConcurrentDictionary<string, DatabaseClaims> ClaimsByDatabase { get; } = new(DatabaseNameComparer.Instance);

        public ExistingDatabaseSpelling Spelling { get; } = new(TimeProvider.System);
    }
}
