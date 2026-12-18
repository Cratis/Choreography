// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Finds the spelling a MongoDB database already has, whatever casing it is asked for in.
/// </summary>
/// <remarks>
/// MongoDB database names are unique without regard to casing, and a second spelling of an existing database is
/// refused ("db already exists with different case"). A namespace can reach the storage in more than one casing - an
/// event store keeps the spelling a namespace was created with ("Hive-Consulting") while a tenant id is lowercase
/// ("hive-consulting") - so the spelling that exists is the one opened. A database that does not exist yet keeps
/// the requested spelling and is looked for again after a short while, in case another writer creates it meanwhile.
/// Each listing caches every database it finds, and concurrent misses that precede a listing share it.
/// </remarks>
/// <param name="timeProvider">The <see cref="TimeProvider"/> telling when a missing database is looked for again.</param>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The semaphore never allocates its optional wait handle.")]
internal sealed class ExistingDatabaseSpelling(TimeProvider timeProvider)
{
    static readonly TimeSpan _missingRecheckInterval = TimeSpan.FromSeconds(10);

    readonly ConcurrentDictionary<string, string> _found = new(DatabaseNameComparer.Instance);
    readonly ConcurrentDictionary<string, DateTimeOffset> _missing = new(DatabaseNameComparer.Instance);

    readonly SemaphoreSlim _listingGate = new(1, 1);
    long _requestStamp;
    long _lastListingStamp;

    /// <summary>
    /// Gets the spelling the database has.
    /// </summary>
    /// <param name="client">The <see cref="IMongoClient"/> the database lives on.</param>
    /// <param name="name">The name of the database, in any casing.</param>
    /// <returns>The name as the database is spelled, or <paramref name="name"/> when it does not exist yet.</returns>
    public string For(IMongoClient client, string name)
    {
        if (TryResolve(name, out var spelling))
        {
            return spelling;
        }

        var requestStamp = Interlocked.Increment(ref _requestStamp);
        _listingGate.Wait();
        try
        {
            if (TryResolve(name, out spelling))
            {
                return spelling;
            }

            var listingStamp = _lastListingStamp;
            IReadOnlyList<string> names = [];
            if (listingStamp < requestStamp)
            {
                listingStamp = Volatile.Read(ref _requestStamp);
                try
                {
                    names = client.ListDatabaseNames(CancellationToken.None).ToList();
                }
                catch (MongoException)
                {
                    // Without access to a listing, use the name as given and back off before retrying.
                }
            }

            return ResolveAfterListing(name, names, listingStamp);
        }
        finally
        {
            _listingGate.Release();
        }
    }

    /// <summary>
    /// Gets the spelling the database has without blocking on the listing.
    /// </summary>
    /// <param name="client">The <see cref="IMongoClient"/> the database lives on.</param>
    /// <param name="name">The name of the database, in any casing.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name as the database is spelled, or <paramref name="name"/> when it does not exist yet.</returns>
    public async ValueTask<string> ForAsync(IMongoClient client, string name, CancellationToken cancellationToken = default)
    {
        if (TryResolve(name, out var spelling))
        {
            return spelling;
        }

        var requestStamp = Interlocked.Increment(ref _requestStamp);
        await _listingGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (TryResolve(name, out spelling))
            {
                return spelling;
            }

            var listingStamp = _lastListingStamp;
            List<string> names = [];
            if (listingStamp < requestStamp)
            {
                listingStamp = Volatile.Read(ref _requestStamp);
                try
                {
                    using var cursor = await client.ListDatabaseNamesAsync(cancellationToken).ConfigureAwait(false);
                    while (await cursor.MoveNextAsync(cancellationToken).ConfigureAwait(false))
                    {
                        names.AddRange(cursor.Current);
                    }
                }
                catch (MongoException)
                {
                    // Without access to a listing, use the name as given and back off before retrying.
                    names.Clear();
                }
            }

            return ResolveAfterListing(name, names, listingStamp);
        }
        finally
        {
            _listingGate.Release();
        }
    }

    /// <summary>
    /// Remembers the spelling confirmed by a claim without waiting for the next listing.
    /// </summary>
    /// <param name="name">The confirmed database name.</param>
    internal void Pin(string name)
    {
        _found[name] = name;
        _missing.TryRemove(name, out _);
    }

    /// <summary>
    /// Clears the cached spelling and any backoff so the next lookup can list again.
    /// </summary>
    /// <param name="name">The database name.</param>
    internal void Forget(string name)
    {
        _found.TryRemove(name, out _);
        _missing.TryRemove(name, out _);
    }

    bool TryResolve(string name, out string spelling)
    {
        if (_found.TryGetValue(name, out var known))
        {
            spelling = known;
            return true;
        }

        spelling = name;
        return _missing.TryGetValue(name, out var lookedAt) && timeProvider.GetUtcNow() - lookedAt < _missingRecheckInterval;
    }

    string ResolveAfterListing(string name, IReadOnlyList<string> names, long listingStamp)
    {
        foreach (var databaseName in names)
        {
            _found.TryAdd(databaseName, databaseName);
            _missing.TryRemove(databaseName, out _);
        }

        // Requests for unseen names that arrived after this listing started still need to check.
        _lastListingStamp = listingStamp;
        if (_found.TryGetValue(name, out var existing))
        {
            return existing;
        }

        _missing[name] = timeProvider.GetUtcNow();
        return name;
    }
}
