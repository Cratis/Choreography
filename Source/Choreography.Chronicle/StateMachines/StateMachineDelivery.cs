// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines;

/// <summary>
/// Marks a reactor call so the targeted machine can defer its first entry until the delivered event is known.
/// </summary>
internal static class StateMachineDelivery
{
    const string ContextKey = "cratis.choreography.state-machine-delivery";

    /// <summary>
    /// Marks the target of a reactor delivery in the request context.
    /// </summary>
    /// <param name="type">The machine type targeted by the delivery.</param>
    /// <param name="key">The machine key targeted by the delivery.</param>
    internal static void Set(Type type, StateMachineKey key) => RequestContext.Set(ContextKey, Target(type, key));

    /// <summary>
    /// Removes the delivery marker from the request context.
    /// </summary>
    internal static void Clear() => RequestContext.Remove(ContextKey);

    /// <summary>
    /// Checks whether the delivery marker targets this machine.
    /// </summary>
    /// <param name="type">The machine type to check.</param>
    /// <param name="key">The machine key to check.</param>
    /// <returns>True if the marker targets the machine; otherwise, false.</returns>
    internal static bool Matches(Type type, StateMachineKey key) => RequestContext.Get(ContextKey) is string target && target == Target(type, key);

    static string Target(Type type, StateMachineKey key) => $"{type.FullName}/{key}";
}
