// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// The exception that is thrown when the namespace that owns a MongoDB jobs database can neither be recorded nor read.
/// No namespace is admitted to the database until a later attempt succeeds.
/// </summary>
/// <param name="database">The name of the jobs database.</param>
public sealed class DatabaseOwnerUnknown(string database)
    : Exception($"The namespace that owns jobs database '{database}' could neither be recorded nor read. Try again.")
{
    /// <summary>
    /// Gets the name of the jobs database.
    /// </summary>
    public string Database { get; } = database;
}
