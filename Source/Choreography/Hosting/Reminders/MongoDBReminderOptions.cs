// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Hosting.Reminders;

/// <summary>
/// Represents the options for <see cref="MongoDBReminderTable"/>.
/// </summary>
public class MongoDBReminderOptions
{
    /// <summary>
    /// The default name of the collection holding the reminders.
    /// </summary>
    public const string DefaultCollectionName = "reminders";

    /// <summary>
    /// Gets or sets the name of the MongoDB database holding the reminders.
    /// </summary>
    public string DatabaseName { get; set; } = "orleans";

    /// <summary>
    /// Gets or sets the name of the collection holding the reminders. Defaults to <see cref="DefaultCollectionName"/>.
    /// </summary>
    public string CollectionName { get; set; } = DefaultCollectionName;
}
