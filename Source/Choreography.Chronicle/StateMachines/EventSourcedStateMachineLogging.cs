// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Chronicle.StateMachines;

internal static partial class EventSourcedStateMachineLogging
{
    [LoggerMessage(LogLevel.Debug, "Transition to '{TargetState}' for event '{EventType}' is not taken - its guards are not satisfied by the model")]
    internal static partial void GuardNotSatisfied(this ILogger logger, Type eventType, Type targetState);

    [LoggerMessage(LogLevel.Debug, "Transition to '{TargetState}' for event '{EventType}' is not taken - the current state does not allow it")]
    internal static partial void CurrentStateDoesNotAllowTransition(this ILogger logger, Type eventType, Type targetState);

    [LoggerMessage(LogLevel.Information, "State '{State}' awaits an entry; last recorded state: '{RecordedState}'")]
    internal static partial void AwaitingEntry(this ILogger logger, Type state, string? recordedState);

    [LoggerMessage(LogLevel.Debug, "Skipping transitions for delivery {SequenceNumber} because it is already covered by a recorded entry")]
    internal static partial void EntryAlreadyRecorded(this ILogger logger, long sequenceNumber);
}
