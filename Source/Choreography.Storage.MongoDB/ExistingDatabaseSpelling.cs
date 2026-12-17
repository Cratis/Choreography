// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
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
/// </remarks>
/// <param name="timeProvider">The <see cref="TimeProvider"/> telling when a missing database is looked for again.</param>
internal sealed class ExistingDatabaseSpelling(TimeProvider timeProvider)
{
    static readonly TimeSpan _missingRecheckInterval = TimeSpan.FromSeconds(10);

    readonly ConcurrentDictionary<string, string> _found = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string, DateTimeOffset> _missing = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the spelling the database has.
    /// </summary>
    /// <param name="client">The <see cref="IMongoClient"/> the database lives on.</param>
    /// <param name="name">The name of the database, in any casing.</param>
    /// <returns>The name as the database is spelled, or <paramref name="name"/> when it does not exist yet.</returns>
    public string For(IMongoClient client, string name) => Find(client, name) ?? name;

    /// <summary>
    /// Finds the confirmed spelling of an existing database.
    /// </summary>
    /// <param name="client">The <see cref="IMongoClient"/> the database lives on.</param>
    /// <param name="name">The name of the database, in any casing.</param>
    /// <returns>The existing spelling, or <see langword="null"/> when it could not be confirmed.</returns>
    public string? Find(IMongoClient client, string name)
    {
        if (_found.TryGetValue(name, out var known))
        {
            return known;
        }

        var now = timeProvider.GetUtcNow();
        if (_missing.TryGetValue(name, out var lookedAt) && now - lookedAt < _missingRecheckInterval)
        {
            return null;
        }

        string? existing = null;
        try
        {
            using var cursor = client.ListDatabaseNames(CancellationToken.None);
            while (existing is null && cursor.MoveNext())
            {
                existing = cursor.Current.FirstOrDefault(candidate => string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase));
            }
        }
        catch (MongoException)
        {
            // Without the right to list databases, or without a server to ask, the spelling is unconfirmed.
            return null;
        }

        if (existing is null)
        {
            _missing[name] = now;
            return null;
        }

        _found[name] = existing;
        _missing.TryRemove(name, out _);
        return existing;
    }
}
