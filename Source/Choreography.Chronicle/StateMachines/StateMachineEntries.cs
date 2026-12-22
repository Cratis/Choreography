// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Orleans.Storage;

namespace Cratis.Choreography.Chronicle.StateMachines;

/// <summary>
/// Reads and records successful entries for one event-sourced state machine, using the provider's ETag.
/// </summary>
/// <param name="storage">The grain storage provider for state machine entries.</param>
/// <param name="type">The Orleans grain type of the machine.</param>
/// <param name="key">The key of the machine.</param>
internal sealed class StateMachineEntries(IGrainStorage storage, string type, StateMachineKey key)
{
    const string StateName = "StateMachineEntry";
    readonly GrainId _id = GrainId.Create("cratis-choreography-state-machine-entry", $"{type}/{key}");
    GrainState<StateMachineEntryState> _record = new(new());

    /// <summary>
    /// Gets whether an entry has been recorded.
    /// </summary>
    public bool Exists => _record.RecordExists;

    /// <summary>
    /// Gets the recorded state name, or null when there is no record.
    /// </summary>
    public string? State => Exists ? _record.State.State : null;

    /// <summary>
    /// Gets whether the delivery is at or before the recorded event sequence number.
    /// </summary>
    /// <param name="sequenceNumber">The sequence number of the delivery.</param>
    /// <returns>True when the delivery is already covered.</returns>
    public bool Covers(long sequenceNumber) => Exists && _record.State.EventSequenceNumber >= sequenceNumber;

    /// <summary>
    /// Refreshes the record and its ETag from storage.
    /// </summary>
    /// <returns>Awaitable task.</returns>
    public async Task Read()
    {
        var record = new GrainState<StateMachineEntryState>(new());
        await storage.ReadStateAsync(StateName, _id, record);
        record.State ??= new();
        _record = record;
    }

    /// <summary>
    /// Records a successful entry without lowering the recorded event sequence number.
    /// </summary>
    /// <param name="state">The full name of the state.</param>
    /// <param name="sequenceNumber">The event sequence number, or null for an entry not caused by a delivery.</param>
    /// <returns>Awaitable task.</returns>
    public async Task Write(string state, long? sequenceNumber)
    {
        if (_record.State.EventSequenceNumber is { } recorded && (sequenceNumber is null || recorded > sequenceNumber))
        {
            sequenceNumber = recorded;
        }

        _record.State = new() { State = state, EventSequenceNumber = sequenceNumber };
        await storage.WriteStateAsync(StateName, _id, _record);
    }
}
