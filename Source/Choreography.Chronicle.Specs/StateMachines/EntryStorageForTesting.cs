// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Orleans.Storage;

namespace Cratis.Choreography.Chronicle.StateMachines;

public class EntryStorageForTesting : IGrainStorage
{
    readonly Dictionary<GrainId, GrainState<StateMachineEntryState>> _records = [];

    public bool FailNextWrite { get; set; }

    public int Reads { get; private set; }

    public int Writes { get; private set; }

    internal StateMachineEntryState? Recorded => _records.Values.SingleOrDefault()?.State;

    public void ReplaceRecord(Type state, long sequenceNumber)
    {
        var record = _records.Values.Single();
        record.State = new() { State = state.FullName!, EventSequenceNumber = sequenceNumber, DeliveryFinished = true };
        record.ETag = Guid.NewGuid().ToString();
    }

    public Task ReadStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
    {
        Reads++;
        if (_records.TryGetValue(grainId, out var record) && record.State is { } state)
        {
            grainState.State = (T)(object)state;
            grainState.ETag = record.ETag;
            grainState.RecordExists = true;
        }

        return Task.CompletedTask;
    }

    public Task WriteStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
    {
        if (FailNextWrite)
        {
            FailNextWrite = false;
            throw new InvalidOperationException();
        }

        _records.TryGetValue(grainId, out var record);
        if (record?.ETag != grainState.ETag)
        {
            throw new InconsistentStateException("Stale entry record", record?.ETag, grainState.ETag);
        }

        Writes++;
        grainState.ETag = Guid.NewGuid().ToString();
        grainState.RecordExists = true;
        _records[grainId] = new((StateMachineEntryState)(object)grainState.State!, grainState.ETag) { RecordExists = true };
        return Task.CompletedTask;
    }

    public Task ClearStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState) => throw new NotSupportedException();
}
