// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines;

/// <summary>
/// Thrown when entry recording is enabled for a reentrant event-sourced state machine.
/// </summary>
/// <param name="stateMachineType">The reentrant machine type.</param>
public class ReentrantStateMachineCannotRecordEntries(Type stateMachineType)
    : Exception($"The reentrant state machine '{stateMachineType.FullName}' cannot record entries. Remove [Reentrant] or disable RecordEntries.");
