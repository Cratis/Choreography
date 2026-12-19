// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Bson;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Stores the namespaces that use a MongoDB jobs database.
/// </summary>
/// <param name="database">The jobs database.</param>
internal sealed class MongoDBNamespaceRecords(IMongoDatabase database) : INamespaceRecords
{
    const int DatabaseDifferCase = 13297;
    const string OwnerId = "owner";
    const int OwnerClaimAttempts = 3;

    /// <summary>
    /// The namespace records. They decide the owner of a database from before owners existed, so they are read and written as the owner is.
    /// </summary>
    readonly IMongoCollection<BsonDocument> _records = database.GetCollection<BsonDocument>(WellKnownCollectionNames.Namespaces)
        .WithWriteConcern(WriteConcern.WMajority)
        .WithReadConcern(ReadConcern.Majority)
        .WithReadPreference(ReadPreference.Primary);

    /// <summary>
    /// The database owner. It decides tenant isolation: it must survive a failover and every process must read the same winner,
    /// whatever the client's own write concern, read concern or read preference is.
    /// </summary>
    readonly IMongoCollection<BsonDocument> _owner = database.GetCollection<BsonDocument>(WellKnownCollectionNames.DatabaseOwner)
        .WithWriteConcern(WriteConcern.WMajority)
        .WithReadConcern(ReadConcern.Majority)
        .WithReadPreference(ReadPreference.Primary);

    /// <inheritdoc/>
    public async Task<IReadOnlyList<NamespaceRecord>> ReadAll(CancellationToken cancellationToken)
    {
        var documents = await _records.Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(cancellationToken).ConfigureAwait(false);
        return documents.ConvertAll(document =>
        {
            var id = document["_id"].AsBsonDocument;
            return new NamespaceRecord(StringOrNull(id["scope"]), StringOrNull(id["namespace"]), document["adopted"].AsBoolean);
        });
    }

    /// <inheritdoc/>
    public Task<bool> HoldsJobs(CancellationToken cancellationToken) =>
        database.GetCollection<BsonDocument>(WellKnownCollectionNames.Jobs).Find(FilterDefinition<BsonDocument>.Empty).AnyAsync(cancellationToken);

    /// <inheritdoc/>
    public async Task Record(NamespaceRecord record, CancellationToken cancellationToken)
    {
        var document = new BsonDocument
        {
            // A silo without scopes asks for a null scope; it is stored as null so that reading it back gives the same key.
            { "_id", new BsonDocument { { "scope", BsonValue.Create(record.Scope) }, { "namespace", BsonValue.Create(record.Namespace) } } },
            { "adopted", record.Adopted }
        };

        // An equivalent claim already exists when the key is taken; its adoption state is preserved.
        await InsertUnlessPresent(_records, document, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<DatabaseOwner?> ReadOwner(CancellationToken cancellationToken)
    {
        var filter = Builders<BsonDocument>.Filter.Eq("_id", OwnerId);
        var document = await _owner.Find(filter).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return document is null ? null : new DatabaseOwner(StringOrNull(document["scope"]), StringOrNull(document["namespace"]));
    }

    /// <inheritdoc/>
    public async Task<DatabaseOwner> ClaimOwner(DatabaseOwner candidate, CancellationToken cancellationToken)
    {
        var document = new BsonDocument
        {
            // One fixed key per database: when two processes claim at once, the duplicate key decides the winner.
            { "_id", OwnerId },
            { "scope", BsonValue.Create(candidate.Scope) },
            { "namespace", BsonValue.Create(candidate.Namespace) }
        };
        for (var attempt = 0; attempt < OwnerClaimAttempts; attempt++)
        {
            if (await InsertUnlessPresent(_owner, document, cancellationToken).ConfigureAwait(false))
            {
                return candidate;
            }

            // Never assume ownership after losing: read the winner, and claim again only if it was removed meanwhile.
            var owner = await ReadOwner(cancellationToken).ConfigureAwait(false);
            if (owner is not null)
            {
                return owner;
            }
        }

        // Fail closed: without a known owner no namespace is admitted.
        throw new DatabaseOwnerUnknown(database.DatabaseNamespace.DatabaseName);
    }

    static string StringOrNull(BsonValue value) => value.IsBsonNull ? null! : value.AsString;

    async Task<bool> InsertUnlessPresent(IMongoCollection<BsonDocument> collection, BsonDocument document, CancellationToken cancellationToken)
    {
        try
        {
            await collection.InsertOneAsync(document, cancellationToken: cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (MongoWriteException exception) when (exception.WriteError.Code == DatabaseDifferCase)
        {
            throw new DatabaseSpelledDifferently(database.DatabaseNamespace.DatabaseName, exception);
        }
        catch (MongoCommandException exception) when (exception.Code == DatabaseDifferCase)
        {
            throw new DatabaseSpelledDifferently(database.DatabaseNamespace.DatabaseName, exception);
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }
}
