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
    GrainState<StateMachineEntryState>? _record;

    /// <summary>
    /// Gets whether an entry has been recorded.
    /// </summary>
    public bool Exists => _record is { RecordExists: true };

    /// <summary>
    /// Gets the recorded state name, or null when there is no record.
    /// </summary>
    public string? State => RecordedEntry?.State;

    /// <summary>
    /// Gets whether the recorded entry belongs to a delivery that has not finished.
    /// </summary>
    public bool HasUnfinishedDelivery => RecordedEntry is { EventSequenceNumber: not null, DeliveryFinished: false };

    /// <summary>
    /// Gets whether the transitions declared for the recorded delivery were evaluated before the recorded entry.
    /// </summary>
    public bool TransitionsEvaluated => RecordedEntry is { TransitionsEvaluated: true };

    /// <summary>
    /// Gets the state the model resolved to when the entry was recorded, or null when it is not known.
    /// </summary>
    public string? ResolvedState => RecordedEntry?.ResolvedState;

    StateMachineEntryState? RecordedEntry => _record is { RecordExists: true } record ? record.State : null;

    /// <summary>
    /// Checks whether this delivery has a recorded entry but has not finished.
    /// </summary>
    /// <param name="sequenceNumber">The sequence number of the delivery.</param>
    /// <returns>True when this is the unfinished delivery.</returns>
    public bool IsUnfinished(long sequenceNumber) =>
        RecordedEntry is { DeliveryFinished: false } entry && entry.EventSequenceNumber == sequenceNumber;

    /// <summary>
    /// Checks whether this delivery precedes the recorded entry or is the delivery that finished.
    /// </summary>
    /// <param name="sequenceNumber">The sequence number of the delivery.</param>
    /// <returns>True when the delivery is already covered.</returns>
    public bool Covers(long sequenceNumber) => RecordedEntry is { EventSequenceNumber: { } recorded } entry &&
        (recorded > sequenceNumber || (recorded == sequenceNumber && entry.DeliveryFinished));

    /// <summary>
    /// Reads the record. An ETag change after the first read invalidates this activation's state.
    /// </summary>
    /// <returns>Awaitable task.</returns>
    /// <exception cref="InconsistentStateException">The record changed since this activation last read or wrote it.</exception>
    public async Task Read()
    {
        var record = new GrainState<StateMachineEntryState>(new());
        await storage.ReadStateAsync(StateName, _id, record);
        if (_record is { } previous && (record.RecordExists != previous.RecordExists || (record.RecordExists && record.ETag != previous.ETag)))
        {
            throw new InconsistentStateException("The state machine entry record changed during this activation.", record.ETag, previous.ETag);
        }

        _record = record;
    }

    /// <summary>
    /// Records a successful entry without lowering the recorded event sequence number.
    /// </summary>
    /// <param name="state">The full name of the state.</param>
    /// <param name="sequenceNumber">The event sequence number, or null for an entry not caused by a delivery.</param>
    /// <param name="resolvedState">The full name of the state the model resolves to.</param>
    /// <param name="transitionsEvaluated">Whether the transitions declared for the delivered event have been evaluated.</param>
    /// <returns>Awaitable task.</returns>
    public Task Write(string state, long? sequenceNumber, string resolvedState, bool transitionsEvaluated)
    {
        var prior = RecordedEntry;
        var retainDelivery = sequenceNumber is null || prior?.EventSequenceNumber > sequenceNumber;
        return Write(new StateMachineEntryState
        {
            State = state,
            EventSequenceNumber = retainDelivery ? prior?.EventSequenceNumber : sequenceNumber,
            DeliveryFinished = retainDelivery && prior is { DeliveryFinished: true },
            TransitionsEvaluated = retainDelivery ? prior is { TransitionsEvaluated: true } : transitionsEvaluated,
            ResolvedState = resolvedState
        });
    }

    /// <summary>
    /// Finishes the recorded delivery when this delivery, or an earlier one that never came back, left it unfinished. The recorded number is kept.
    /// </summary>
    /// <param name="sequenceNumber">The sequence number of the delivery.</param>
    /// <returns>Awaitable task.</returns>
    public Task Finish(long sequenceNumber)
    {
        var entry = RecordedEntry;
        return entry is { DeliveryFinished: false } && entry.EventSequenceNumber <= sequenceNumber
            ? Write(new StateMachineEntryState
            {
                State = entry.State,
                EventSequenceNumber = entry.EventSequenceNumber,
                DeliveryFinished = true,
                TransitionsEvaluated = entry.TransitionsEvaluated,
                ResolvedState = entry.ResolvedState
            })
            : Task.CompletedTask;
    }

    async Task Write(StateMachineEntryState state)
    {
        var record = new GrainState<StateMachineEntryState>(state, _record?.ETag) { RecordExists = Exists };
        await storage.WriteStateAsync(StateName, _id, record);
        record.RecordExists = true;
        _record = record;
    }
}
