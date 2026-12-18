// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Records a namespace that uses a jobs database.
/// </summary>
/// <param name="Scope">The storage scope.</param>
/// <param name="Namespace">The namespace within the scope.</param>
/// <param name="Adopted">Whether the database already held jobs whose namespace could not be determined.</param>
internal sealed record NamespaceRecord(string Scope, string Namespace, bool Adopted);
