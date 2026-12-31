// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Hosting.Reminders;

internal static partial class MongoDBReminderTableLogging
{
    [LoggerMessage(LogLevel.Error, "The reminder table operation {Operation} failed")]
    internal static partial void OperationFailed(this ILogger<MongoDBReminderTable> logger, Exception exception, string operation);
}
