// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Storage.MongoDB;

internal static partial class MongoDBJobsStorageLogging
{
    [LoggerMessage(LogLevel.Warning, "Jobs for scope '{Scope}' and namespace '{Namespace}' use database '{Database}': MongoDB database names ignore case, so '{RequestedDatabase}' is the same database")]
    internal static partial void SharesDatabaseByCase(this ILogger<MongoDBJobsStorage> logger, string scope, string @namespace, string database, string requestedDatabase);
}
