// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Orleans.Configuration;

namespace Cratis.Choreography.Hosting.Reminders;

/// <summary>
/// Represents an Orleans <see cref="IReminderTable"/> that keeps reminders in MongoDB, so a reminder survives a restart of
/// the whole cluster.
/// </summary>
/// <remarks>
/// <para>
/// Written for the Orleans 10 reminder service, because the 9.x table in <c lang="text">Orleans.Providers.MongoDB</c> makes that
/// service stop responding. The behavior follows what Orleans asks of a table, which the original table taught:
/// </para>
/// <list type="bullet">
/// <item>Reminders are scoped by the service id, so services can share one database.</item>
/// <item>A write is one atomic upsert that gives the reminder a new version; removing needs the version the caller last saw, so
/// a reminder that was replaced meanwhile is not removed by mistake.</item>
/// <item>Reading by range is how a silo finds the reminders it owns. The range is (begin, end] on the grain hash and wraps
/// around the ring when begin is not below end, which includes begin equal to end meaning every reminder.</item>
/// <item>The grain hash is indexed with the service id, because that is how every silo reads on startup and on every change of
/// membership.</item>
/// </list>
/// </remarks>
/// <param name="client">The <see cref="IMongoClient"/> to use.</param>
/// <param name="options">The <see cref="MongoDBReminderOptions"/>.</param>
/// <param name="clusterOptions">The <see cref="ClusterOptions"/>, for the service id.</param>
/// <param name="logger">The logger.</param>
public class MongoDBReminderTable(
    IMongoClient client,
    IOptions<MongoDBReminderOptions> options,
    IOptions<ClusterOptions> clusterOptions,
    ILogger<MongoDBReminderTable> logger) : IReminderTable
{
    const int DuplicateKey = 11000;
    static readonly FilterDefinitionBuilder<MongoDBReminderDocument> _filter = Builders<MongoDBReminderDocument>.Filter;
    readonly string _serviceId = clusterOptions.Value.ServiceId ?? string.Empty;
    IMongoCollection<MongoDBReminderDocument>? _collection;

    IMongoCollection<MongoDBReminderDocument> Collection => _collection ?? throw new InvalidOperationException("The reminder table has not been started");

    /// <inheritdoc/>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        var collection = client.GetDatabase(options.Value.DatabaseName).GetCollection<MongoDBReminderDocument>(options.Value.CollectionName);
        await collection.Indexes.CreateOneAsync(
            new CreateIndexModel<MongoDBReminderDocument>(
                Builders<MongoDBReminderDocument>.IndexKeys.Ascending(_ => _.ServiceId).Ascending(_ => _.GrainHash),
                new CreateIndexOptions { Name = "by-service-and-grain-hash" }),
            cancellationToken: cancellationToken);
        _collection = collection;
    }

    /// <inheritdoc/>
    public Task<ReminderTableData> ReadRows(GrainId grainId) => Run(nameof(ReadRows), async () =>
    {
        var rows = await Collection.Find(_filter.And(
            _filter.Eq(_ => _.ServiceId, _serviceId),
            _filter.Eq(_ => _.GrainHash, grainId.GetUniformHashCode()),
            _filter.Eq(_ => _.GrainId, grainId.ToString()))).ToListAsync();
        return new ReminderTableData(rows.Select(_ => _.ToEntry()));
    });

    /// <inheritdoc/>
    public Task<ReminderTableData> ReadRows(uint begin, uint end) => Run(nameof(ReadRows), async () =>
    {
        // (begin, end] on the ring; when begin is not below end the range wraps past the top of the hash space.
        var range = begin < end
            ? _filter.And(_filter.Gt(_ => _.GrainHash, begin), _filter.Lte(_ => _.GrainHash, end))
            : _filter.Or(_filter.Gt(_ => _.GrainHash, begin), _filter.Lte(_ => _.GrainHash, end));
        var rows = await Collection.Find(_filter.And(_filter.Eq(_ => _.ServiceId, _serviceId), range)).ToListAsync();
        return new ReminderTableData(rows.Select(_ => _.ToEntry()));
    });

    /// <inheritdoc/>
    public Task<ReminderEntry?> ReadRow(GrainId grainId, string reminderName) => Run(nameof(ReadRow), async () =>
    {
        var id = MongoDBReminderDocument.IdFor(_serviceId, grainId, reminderName);
        var row = await Collection.Find(_filter.Eq(_ => _.Id, id)).FirstOrDefaultAsync();
        return row?.ToEntry();
    });

    /// <inheritdoc/>
    public Task<string?> UpsertRow(ReminderEntry entry) => Run<string?>(nameof(UpsertRow), async () =>
    {
        if (entry.GrainId.IsDefault)
        {
            throw new InvalidOperationException("The grain id of a reminder is default. Was a reminder registered from a client?");
        }

        var eTag = Guid.NewGuid().ToString();
        var document = MongoDBReminderDocument.From(_serviceId, entry, eTag);
        var update = Builders<MongoDBReminderDocument>.Update
            .Set(_ => _.ServiceId, document.ServiceId)
            .Set(_ => _.GrainId, document.GrainId)
            .Set(_ => _.GrainHash, document.GrainHash)
            .Set(_ => _.ReminderName, document.ReminderName)
            .Set(_ => _.ETag, document.ETag)
            .Set(_ => _.PeriodTicks, document.PeriodTicks)
            .Set(_ => _.StartAt, document.StartAt);

        try
        {
            await Collection.UpdateOneAsync(_filter.Eq(_ => _.Id, document.Id), update, new UpdateOptions { IsUpsert = true });
        }
        catch (MongoWriteException ex) when (ex.WriteError.Code == DuplicateKey)
        {
            // Two silos upserted the same new reminder at once and one lost the insert. The document now exists, so updating it succeeds.
            await Collection.UpdateOneAsync(_filter.Eq(_ => _.Id, document.Id), update, new UpdateOptions { IsUpsert = true });
        }

        entry.ETag = eTag;
        return eTag;
    });

    /// <inheritdoc/>
    public Task<bool> RemoveRow(GrainId grainId, string reminderName, string eTag) => Run(nameof(RemoveRow), async () =>
    {
        var id = MongoDBReminderDocument.IdFor(_serviceId, grainId, reminderName);
        var result = await Collection.DeleteOneAsync(_filter.And(_filter.Eq(_ => _.Id, id), _filter.Eq(_ => _.ETag, eTag)));
        return result.DeletedCount > 0;
    });

    /// <inheritdoc/>
    public Task TestOnlyClearTable() => Run(nameof(TestOnlyClearTable), async () =>
    {
        await Collection.DeleteManyAsync(_filter.Eq(_ => _.ServiceId, _serviceId));
        return true;
    });

    async Task<T> Run<T>(string operation, Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception exception)
        {
            // Orleans retries reminder operations; the log is how a table that cannot be reached is noticed meanwhile.
            logger.OperationFailed(exception, operation);
            throw;
        }
    }
}
