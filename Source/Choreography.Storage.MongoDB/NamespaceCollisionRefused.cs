// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// The exception that is thrown when a namespace would share a MongoDB jobs database claimed by another namespace.
/// </summary>
/// <param name="scope">The requested scope.</param>
/// <param name="namespace">The requested namespace.</param>
/// <param name="otherScope">The scope that already claims the database.</param>
/// <param name="otherNamespace">The namespace that already claims the database.</param>
/// <param name="database">The name of the jobs database.</param>
public sealed class NamespaceCollisionRefused(string scope, string @namespace, string otherScope, string otherNamespace, string database)
    : Exception($"Jobs for scope '{scope}' and namespace '{@namespace}' would use database '{database}', which holds the jobs of namespace '{otherNamespace}' in scope '{otherScope}'. MongoDB database names ignore case, so the two would share one jobs database. Set MongoDBJobsStorageOptions.DatabaseNameResolver to return distinct database names for them.")
{
    /// <summary>
    /// Gets the requested scope.
    /// </summary>
    public string Scope { get; } = scope;

    /// <summary>
    /// Gets the requested namespace.
    /// </summary>
    public string Namespace { get; } = @namespace;

    /// <summary>
    /// Gets the scope that already claims the database.
    /// </summary>
    public string OtherScope { get; } = otherScope;

    /// <summary>
    /// Gets the namespace that already claims the database.
    /// </summary>
    public string OtherNamespace { get; } = otherNamespace;

    /// <summary>
    /// Gets the name of the jobs database.
    /// </summary>
    public string Database { get; } = database;
}
