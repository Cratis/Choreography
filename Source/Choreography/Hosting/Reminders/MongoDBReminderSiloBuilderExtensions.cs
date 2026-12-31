// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Orleans.Configuration;

namespace Cratis.Choreography.Hosting.Reminders;

/// <summary>
/// Extension methods for keeping Orleans reminders in MongoDB.
/// </summary>
public static class MongoDBReminderSiloBuilderExtensions
{
    /// <summary>
    /// Keeps the silo's reminders in MongoDB, so they survive a restart of the whole cluster.
    /// </summary>
    /// <param name="silo">The <see cref="ISiloBuilder"/>.</param>
    /// <param name="connectionString">The MongoDB connection string.</param>
    /// <param name="configure">Optional configuration of the <see cref="MongoDBReminderOptions"/>, for the database and collection name.</param>
    /// <returns>The <see cref="ISiloBuilder"/> for continuation.</returns>
    /// <remarks>
    /// Use this instead of <c lang="csharp">UseInMemoryReminderService</c> and never together with the MongoDB reminder table of
    /// <c lang="text">Orleans.Providers.MongoDB</c>, which is a 9.x binary that stops the 10.x reminder service from responding.
    /// <c lang="csharp">AddCratisChoreography</c> calls this when its grain storage is MongoDB.
    /// </remarks>
    public static ISiloBuilder UseCratisChoreographyMongoDBReminders(this ISiloBuilder silo, string connectionString, Action<MongoDBReminderOptions>? configure = null)
    {
        silo.AddReminders();
        silo.Services.Configure<MongoDBReminderOptions>(reminderOptions => configure?.Invoke(reminderOptions));
        silo.Services.AddSingleton<IReminderTable>(services => new MongoDBReminderTable(
            new MongoClient(connectionString),
            services.GetRequiredService<IOptions<MongoDBReminderOptions>>(),
            services.GetRequiredService<IOptions<ClusterOptions>>(),
            services.GetRequiredService<ILogger<MongoDBReminderTable>>()));
        return silo;
    }
}
