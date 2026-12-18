// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB;

/// <summary>
/// Records the namespace that owns a jobs database.
/// </summary>
/// <param name="Scope">The storage scope of the owner.</param>
/// <param name="Namespace">The namespace of the owner within the scope.</param>
internal sealed record DatabaseOwner(string Scope, string Namespace);
