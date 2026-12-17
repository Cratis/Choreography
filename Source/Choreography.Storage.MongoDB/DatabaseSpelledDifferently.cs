// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// The exception that is thrown when MongoDB refuses a write because the database exists under another spelling.
/// </summary>
/// <param name="database">The attempted database name.</param>
/// <param name="innerException">The failure returned by MongoDB.</param>
[SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "Internal signal for retrying a database claim, not a public exception contract.")]
internal sealed class DatabaseSpelledDifferently(string database, Exception innerException)
    : Exception($"MongoDB database '{database}' already exists under another spelling.", innerException);
