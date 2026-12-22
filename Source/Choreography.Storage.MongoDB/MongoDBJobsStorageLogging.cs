// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Storage.MongoDB;

internal static partial class MongoDBJobsStorageLogging
{
    [LoggerMessage(LogLevel.Warning, "Jobs for scope '{Scope}' and namespace '{Namespace}' use database '{Database}': MongoDB database names ignore case, so '{RequestedDatabase}' is the same database")]
    internal static partial void SharesDatabaseByCase(this ILogger<MongoDBJobsStorage> logger, string scope, string @namespace, string database, string requestedDatabase);

    [LoggerMessage(LogLevel.Information, "Namespace '{Namespace}' in scope '{Scope}' and namespace '{OtherNamespace}' in scope '{OtherScope}' share database '{Database}' but keep separate jobs.")]
    internal static partial void ServesCollidingNamespaces(this ILogger<MongoDBJobsStorage> logger, string scope, string @namespace, string otherScope, string otherNamespace, string database);

    [LoggerMessage(LogLevel.Error, "Database '{Database}' holds jobs stored before namespaces were separated. Their namespace is unknown, so they are kept but not run. See the MongoDB storage documentation or set MongoDBJobsStorageOptions.LegacyJobsOwners to recover them.")]
    internal static partial void HidesJobsWithoutNamespace(this ILogger<MongoDBJobsStorage> logger, string database);

    [LoggerMessage(LogLevel.Information, "Jobs for scope '{Scope}' and namespace '{Namespace}' use collections with suffix '{Suffix}' in database '{Database}'.")]
    internal static partial void UsesNamespaceCollections(this ILogger<MongoDBJobsStorage> logger, string scope, string @namespace, string database, string suffix);
}
