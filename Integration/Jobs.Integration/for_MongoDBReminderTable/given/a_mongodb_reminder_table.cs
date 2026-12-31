// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Hosting.Reminders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Orleans.Configuration;

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBReminderTable.given;

/// <summary>
/// A <see cref="MongoDBReminderTable"/> against a real MongoDB on <c lang="text">localhost:27017</c>, in a database of its own
/// that is dropped when the spec is done.
/// </summary>
public class a_mongodb_reminder_table : Specification, IDisposable
{
    protected static readonly GrainId _grain = GrainId.Create("test", "grain-1");
    protected static readonly DateTime _startAt = new(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    readonly string _databaseName = $"choreography-reminders-{Guid.NewGuid():N}";
    readonly MongoClient _client = new(JobsClusterFixture.ConnectionString);
    protected MongoDBReminderTable _table;

    async Task Establish() => _table = await CreateTable("service-a");

    /// <summary>
    /// Creates and starts a table the way a silo does, for a service. A new table over the same database is a restarted silo.
    /// </summary>
    /// <param name="serviceId">The Orleans service id.</param>
    /// <returns>The started table.</returns>
    protected async Task<MongoDBReminderTable> CreateTable(string serviceId)
    {
        var table = new MongoDBReminderTable(
            _client,
            Options.Create(new MongoDBReminderOptions { DatabaseName = _databaseName }),
            Options.Create(new ClusterOptions { ServiceId = serviceId }),
            NullLogger<MongoDBReminderTable>.Instance);
        await table.StartAsync();
        return table;
    }

    protected static ReminderEntry Entry(GrainId grain, string name, TimeSpan? period = null) => new()
    {
        GrainId = grain,
        ReminderName = name,
        StartAt = _startAt,
        Period = period ?? TimeSpan.FromMinutes(1)
    };

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        _client.DropDatabase(_databaseName);
        _client.Dispose();
    }
}
