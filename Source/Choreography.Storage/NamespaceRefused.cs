// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage;

/// <summary>
/// The base for exceptions a jobs storage throws when it refuses to serve a scope and namespace, for example to keep
/// tenants apart. <c>IJobs.Start</c> reports it as <c>StartJobError.NamespaceRefused</c> instead of throwing.
/// </summary>
/// <param name="scope">The refused scope.</param>
/// <param name="namespace">The refused namespace.</param>
/// <param name="message">The message that describes the refusal.</param>
public abstract class NamespaceRefused(string scope, string @namespace, string message) : Exception(message)
{
    /// <summary>
    /// Gets the refused scope.
    /// </summary>
    public string Scope { get; } = scope;

    /// <summary>
    /// Gets the refused namespace.
    /// </summary>
    public string Namespace { get; } = @namespace;
}
