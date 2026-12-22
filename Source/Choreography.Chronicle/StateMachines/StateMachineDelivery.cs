// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines;

/// <summary>
/// Marks a reactor call so the targeted machine can defer its first entry until the delivered event is known.
/// </summary>
internal static class StateMachineDelivery
{
    const string ContextKey = "cratis.choreography.state-machine-delivery";

    internal static void Set(Type type, StateMachineKey key) => RequestContext.Set(ContextKey, Target(type, key));

    internal static void Clear() => RequestContext.Remove(ContextKey);

    internal static bool Matches(Type type, StateMachineKey key) => RequestContext.Get(ContextKey) is string target && target == Target(type, key);

    static string Target(Type type, StateMachineKey key) => $"{type.FullName}/{key}";
}
