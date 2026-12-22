// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines;

/// <summary>
/// The last recorded entry of a state machine.
/// </summary>
[GenerateSerializer]
[Alias("Cratis.Choreography.Chronicle.StateMachines.StateMachineEntryState")]
internal sealed class StateMachineEntryState
{
    /// <summary>
    /// Gets or sets the full name of the state whose entry actions completed.
    /// </summary>
    [Id(0)]
    public string State { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the last recorded event sequence number, if there is one.
    /// </summary>
    [Id(1)]
    public long? EventSequenceNumber { get; set; }

    /// <summary>
    /// Gets or sets whether the delivery recorded in <see cref="EventSequenceNumber"/> finished.
    /// </summary>
    [Id(2)]
    public bool DeliveryFinished { get; set; }

    /// <summary>
    /// Gets or sets whether the transitions declared for the delivered event were evaluated before this entry.
    /// </summary>
    [Id(3)]
    public bool TransitionsEvaluated { get; set; }

    /// <summary>
    /// Gets or sets the full name of the state the model resolved to when the entry was recorded. It differs from
    /// <see cref="State"/> when transitions moved the machine beyond its model.
    /// </summary>
    [Id(4)]
    public string? ResolvedState { get; set; }
}
