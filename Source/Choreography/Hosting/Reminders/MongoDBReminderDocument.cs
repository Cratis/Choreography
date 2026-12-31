// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Bson.Serialization.Attributes;

namespace Cratis.Choreography.Hosting.Reminders;

/// <summary>
/// Represents the stored form of one Orleans reminder.
/// </summary>
/// <remarks>
/// The period is stored as ticks and the hash as a <see cref="long"/>: the default representations of a time span (a string)
/// and of an unsigned integer are neither ordered nor stable across driver versions, and the hash is compared by range.
/// </remarks>
public class MongoDBReminderDocument
{
    /// <summary>
    /// Gets or sets the identifier - service, grain and reminder name together, so a reminder is one document.
    /// </summary>
    [BsonId]
    public string Id { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Orleans service the reminder belongs to, so services can share a database.
    /// </summary>
    public string ServiceId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the grain the reminder fires on.
    /// </summary>
    public string GrainId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the uniform hash of the grain, which decides which silo owns the reminder.
    /// </summary>
    public long GrainHash { get; set; }

    /// <summary>
    /// Gets or sets the name of the reminder.
    /// </summary>
    public string ReminderName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the version of the reminder, changed on every write.
    /// </summary>
    public string ETag { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the period between ticks, in ticks.
    /// </summary>
    public long PeriodTicks { get; set; }

    /// <summary>
    /// Gets or sets when the reminder first fires.
    /// </summary>
    [BsonDateTimeOptions(Kind = DateTimeKind.Utc)]
    public DateTime StartAt { get; set; }

    /// <summary>
    /// Creates the identifier of a reminder.
    /// </summary>
    /// <param name="serviceId">The Orleans service.</param>
    /// <param name="grainId">The grain.</param>
    /// <param name="reminderName">The name of the reminder.</param>
    /// <returns>The identifier.</returns>
    public static string IdFor(string serviceId, GrainId grainId, string reminderName) => $"{serviceId}_{grainId}_{reminderName}";

    /// <summary>
    /// Creates the stored form of a reminder.
    /// </summary>
    /// <param name="serviceId">The Orleans service.</param>
    /// <param name="entry">The reminder.</param>
    /// <param name="eTag">The new version.</param>
    /// <returns>The document.</returns>
    public static MongoDBReminderDocument From(string serviceId, ReminderEntry entry, string eTag) => new()
    {
        Id = IdFor(serviceId, entry.GrainId, entry.ReminderName),
        ServiceId = serviceId,
        GrainId = entry.GrainId.ToString(),
        GrainHash = entry.GrainId.GetUniformHashCode(),
        ReminderName = entry.ReminderName,
        ETag = eTag,
        PeriodTicks = entry.Period.Ticks,
        StartAt = entry.StartAt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(entry.StartAt, DateTimeKind.Utc) : entry.StartAt.ToUniversalTime()
    };

    /// <summary>
    /// Converts the stored form back to a reminder.
    /// </summary>
    /// <returns>The reminder.</returns>
    public ReminderEntry ToEntry() => new()
    {
        GrainId = Orleans.Runtime.GrainId.Parse(GrainId),
        ReminderName = ReminderName,
        ETag = ETag,
        Period = TimeSpan.FromTicks(PeriodTicks),
        StartAt = StartAt
    };
}
