// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.Integration.Entries;
using Cratis.Choreography.Chronicle.StateMachines;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Storage;

namespace Cratis.Choreography.Chronicle.Integration.for_event_sourced_state_machines;

[Collection(StateMachineClusterCollection.Name)]
public class when_recording_entries_in_mongodb : Specification
{
    const string StateName = "StateMachineEntry";
    readonly GrainId _id = GrainId.Create("cratis-choreography-state-machine-entry", $"document/entries/spec/{Guid.NewGuid():N}");
    RecordedEntryClusterFixture _fixture = null!;
    IGrainStorage _storage = null!;
    readonly GrainState<StateMachineEntryState> _initial = new(new());
    readonly GrainState<StateMachineEntryState> _readBack = new(new());
    Exception? _staleWrite;

    void Establish()
    {
        _fixture = new();
        _storage = RecordedEntryClusterFixture.Services(_fixture.Cluster.Primary)
            .GetRequiredKeyedService<IGrainStorage>(RecordedEntryClusterConfigurator.MongoProvider);
    }

    async Task Because()
    {
        _initial.State = new() { State = "Draft" };
        await _storage.WriteStateAsync(StateName, _id, _initial);
        await _storage.ReadStateAsync(StateName, _id, _readBack);

        var winner = new GrainState<StateMachineEntryState>(new() { State = "Submitted", EventSequenceNumber = 5 }, _readBack.ETag) { RecordExists = true };
        await _storage.WriteStateAsync(StateName, _id, winner);
        _initial.State = new() { State = "Draft", EventSequenceNumber = 3 };
        _staleWrite = await Catch.Exception(() => _storage.WriteStateAsync(StateName, _id, _initial));
    }

    async Task Destroy()
    {
        try
        {
            var current = new GrainState<StateMachineEntryState>(new());
            await _storage.ReadStateAsync(StateName, _id, current);
            if (current.RecordExists)
            {
                await _storage.ClearStateAsync(StateName, _id, current);
            }
        }
        finally
        {
            _fixture.Dispose();
        }
    }

    [Fact] void should_round_trip_a_record_and_refuse_a_stale_write()
    {
        var entry = Assert.IsType<StateMachineEntryState>(_readBack.State);
        entry.State.ShouldEqual("Draft");
        entry.EventSequenceNumber.ShouldBeNull();
        _staleWrite.ShouldBeOfExactType<InconsistentStateException>();
    }
}
