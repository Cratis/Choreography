// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines;

/// <summary>
/// The exception that is thrown when an event is delivered to a state machine that records its entries while another
/// delivery is still running, which a reentrant grain allows. The delivery that is running is not affected.
/// </summary>
/// <param name="type">The type of state machine.</param>
/// <param name="key">The key of the state machine.</param>
public class StateMachineIsAlreadyRefreshing(Type type, StateMachineKey key)
    : Exception($"The state machine '{type.FullName}' with key '{key}' is already handling a delivered event - it handles one at a time when it records entries");
