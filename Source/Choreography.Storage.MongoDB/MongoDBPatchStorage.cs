// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Patching;
using Cratis.Choreography.Storage.MongoDB.Patching;
using Cratis.Choreography.Storage.Patching;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Represents an <see cref="IPatchStorage"/> implementation for MongoDB.
/// </summary>
/// <param name="client">The <see cref="IMongoClient"/> to resolve the database from.</param>
/// <param name="options"><see cref="MongoDBPatchStorageOptions"/> to use.</param>
public class MongoDBPatchStorage(IMongoClient client, IOptions<MongoDBPatchStorageOptions> options) : IPatchStorage
{
    readonly ExistingDatabaseSpelling _spelling = new(TimeProvider.System);

    /// <inheritdoc/>
    public async Task<IEnumerable<AppliedPatch>> GetAll()
    {
        var patches = await Patches();
        var documents = await patches.Find(FilterDefinition<PatchDocument>.Empty).ToListAsync();
        return documents.Select(_ => new AppliedPatch(_.Name, SemanticVersion.Parse(_.Version), new DateTimeOffset(DateTime.SpecifyKind(_.AppliedAt, DateTimeKind.Utc))));
    }

    /// <inheritdoc/>
    public async Task<bool> Has(string patchName) =>
        await (await Patches()).CountDocumentsAsync(_ => _.Name == patchName, new CountOptions { Limit = 1 }) > 0;

    /// <inheritdoc/>
    public async Task Save(AppliedPatch patch) =>
        await (await Patches()).ReplaceOneAsync(
            _ => _.Name == patch.Name,
            new PatchDocument { Name = patch.Name, Version = patch.Version.ToString(), AppliedAt = patch.AppliedAt.UtcDateTime },
            new ReplaceOptions { IsUpsert = true });

    /// <inheritdoc/>
    public Task<SemanticVersion?> GetPatchedVersion() => GetVersion(PatchVersionDocument.Patched);

    /// <inheritdoc/>
    public Task SetPatchedVersion(SemanticVersion version) => SetVersion(PatchVersionDocument.Patched, version);

    /// <inheritdoc/>
    public Task<SemanticVersion?> GetHostVersion() => GetVersion(PatchVersionDocument.Host);

    /// <inheritdoc/>
    public Task SetHostVersion(SemanticVersion version) => SetVersion(PatchVersionDocument.Host, version);

    async Task<SemanticVersion?> GetVersion(string id)
    {
        var versions = await Versions();
        var document = await versions.Find(_ => _.Id == id).FirstOrDefaultAsync();
        return document is null ? null : SemanticVersion.Parse(document.Version);
    }

    async Task SetVersion(string id, SemanticVersion version) =>
        await (await Versions()).ReplaceOneAsync(
            _ => _.Id == id,
            new PatchVersionDocument { Id = id, Version = version.ToString() },
            new ReplaceOptions { IsUpsert = true });

    async Task<IMongoDatabase> Database() => client.GetDatabase(await _spelling.ForAsync(client, options.Value.DatabaseName));

    async Task<IMongoCollection<PatchDocument>> Patches() => (await Database()).GetCollection<PatchDocument>(WellKnownCollectionNames.Patches);

    async Task<IMongoCollection<PatchVersionDocument>> Versions() => (await Database()).GetCollection<PatchVersionDocument>(WellKnownCollectionNames.PatchVersions);
}
