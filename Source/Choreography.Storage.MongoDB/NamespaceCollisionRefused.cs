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
/// <param name="requestedDatabase">The database name resolved for the requested namespace, when known.</param>
public sealed class NamespaceCollisionRefused(string scope, string @namespace, string otherScope, string otherNamespace, string database, string? requestedDatabase)
    : Exception(MessageFor(scope, @namespace, otherScope, otherNamespace, database, requestedDatabase))
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NamespaceCollisionRefused"/> class for names that differ only by case.
    /// </summary>
    /// <param name="scope">The requested scope.</param>
    /// <param name="namespace">The requested namespace.</param>
    /// <param name="otherScope">The scope that already claims the database.</param>
    /// <param name="otherNamespace">The namespace that already claims the database.</param>
    /// <param name="database">The name of the jobs database.</param>
    public NamespaceCollisionRefused(string scope, string @namespace, string otherScope, string otherNamespace, string database)
        : this(scope, @namespace, otherScope, otherNamespace, database, null)
    {
    }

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

    /// <summary>
    /// Gets the database name resolved for the requested namespace, or <see langword="null"/> when it is not known.
    /// </summary>
    public string? RequestedDatabase { get; } = requestedDatabase;

    static string MessageFor(string scope, string @namespace, string otherScope, string otherNamespace, string database, string? requestedDatabase)
    {
        var reason = string.Equals(requestedDatabase, database, StringComparison.Ordinal)
            ? "Both resolve to the same database name, so the two would share one jobs database."
            : "MongoDB database names ignore case, so the two would share one jobs database.";
        return $"Jobs for scope '{scope}' and namespace '{@namespace}' would use database '{database}', which holds the jobs of namespace '{otherNamespace}' in scope '{otherScope}'. {reason} Set MongoDBJobsStorageOptions.DatabaseNameResolver to return distinct database names for them.";
    }
}
