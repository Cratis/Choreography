// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Identifies the namespace that can access all legacy jobs in the default collections of a shared database.
/// </summary>
/// <param name="Scope">The owner's storage scope.</param>
/// <param name="Namespace">The owner's namespace. Its spelling is resolved in the same way as a storage claim.</param>
public sealed record LegacyJobsOwner(string? Scope, string? Namespace);
