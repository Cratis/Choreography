// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage;

/// <summary>
/// Optional capability for jobs storage that can identify the stored spelling of a namespace.
/// </summary>
public interface ICanonicalNamespaces
{
    /// <summary>
    /// Gets the spelling under which storage holds the namespace's jobs within the scope.
    /// </summary>
    /// <param name="scope">The storage scope.</param>
    /// <param name="namespace">The namespace within the scope.</param>
    /// <returns>The stored spelling, or <paramref name="namespace"/> if it is unchanged or cannot be determined.</returns>
    /// <remarks>
    /// Never return a spelling that storage keeps apart from the requested namespace. Looking up the returned spelling
    /// in the same scope must return that spelling unchanged. This lookup must be cheap enough to use on every jobs call.
    /// </remarks>
    string GetCanonicalNamespace(string scope, string @namespace);
}
