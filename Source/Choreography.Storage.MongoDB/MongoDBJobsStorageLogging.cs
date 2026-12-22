// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Storage.MongoDB;

internal static partial class MongoDBJobsStorageLogging
{
    [LoggerMessage(LogLevel.Warning, "Jobs for scope '{Scope}' and namespace '{Namespace}' use database '{Database}': MongoDB database names ignore case, so '{RequestedDatabase}' is the same database")]
    internal static partial void SharesDatabaseByCase(this ILogger<MongoDBJobsStorage> logger, string scope, string @namespace, string database, string requestedDatabase);

    [LoggerMessage(LogLevel.Error, "Database '{Database}' already holds jobs of namespace '{Namespace}' in scope '{Scope}' and namespace '{OtherNamespace}' in scope '{OtherScope}'. It is still served so no job is stranded. Set MongoDBJobsStorageOptions.DatabaseNameResolver to return distinct database names for them.")]
    internal static partial void ServesCollidingNamespaces(this ILogger<MongoDBJobsStorage> logger, string scope, string @namespace, string otherScope, string otherNamespace, string database);

    [LoggerMessage(LogLevel.Information, "Namespace '{Namespace}' in scope '{Scope}' and namespace '{OtherNamespace}' in scope '{OtherScope}' share database '{Database}' but keep separate jobs.")]
    internal static partial void SeparatesCollidingNamespaces(this ILogger<MongoDBJobsStorage> logger, string scope, string @namespace, string otherScope, string otherNamespace, string database);

    [LoggerMessage(LogLevel.Error, "Database '{Database}' holds job records in its default collections. No legacy owner is configured, so these records are kept but not visible to any namespace. See the MongoDB storage documentation or set MongoDBJobsStorageOptions.LegacyJobsOwners to recover them.")]
    internal static partial void HidesJobsWithoutNamespace(this ILogger<MongoDBJobsStorage> logger, string database);

    [LoggerMessage(LogLevel.Error, "Legacy owner namespace '{Namespace}' in scope '{Scope}' uses the default collections in database '{Database}', but its separate jobs collection '{Collection}' still holds job records. These records are kept but no longer visible to the owner. See the MongoDB storage documentation before changing legacy ownership.")]
    internal static partial void HidesSeparateJobsFromLegacyOwner(this ILogger<MongoDBJobsStorage> logger, string scope, string @namespace, string database, string collection);

    [LoggerMessage(LogLevel.Warning, "Database '{Database}' holds job records in its default collections. They are visible only to the configured legacy owner, namespace '{Namespace}' in scope '{Scope}'.")]
    internal static partial void KeepsJobsForLegacyOwner(this ILogger<MongoDBJobsStorage> logger, string? scope, string? @namespace, string database);

    [LoggerMessage(LogLevel.Information, "Jobs for scope '{Scope}' and namespace '{Namespace}' use collections with suffix '{Suffix}' in database '{Database}'.")]
    internal static partial void UsesNamespaceCollections(this ILogger<MongoDBJobsStorage> logger, string scope, string @namespace, string database, string suffix);
}
