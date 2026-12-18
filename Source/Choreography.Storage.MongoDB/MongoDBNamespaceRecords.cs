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

    readonly IMongoCollection<BsonDocument> _records = database.GetCollection<BsonDocument>(WellKnownCollectionNames.Namespaces);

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
        try
        {
            await _records.InsertOneAsync(document, cancellationToken: cancellationToken).ConfigureAwait(false);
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
            // An equivalent claim already exists; preserve its adoption state.
        }
    }

    static string StringOrNull(BsonValue value) => value.IsBsonNull ? null! : value.AsString;
}
