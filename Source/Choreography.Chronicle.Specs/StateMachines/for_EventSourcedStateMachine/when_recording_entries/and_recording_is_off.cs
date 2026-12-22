// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_recording_is_off : given.a_subscription_with_recorded_entries
{
    void Establish()
    {
        _options = new();
        _model = new(typeof(SubscriptionMachine.Active));
    }

    async Task Because()
    {
        await Activate();
        await Activate();
    }

    [Fact] void should_run_entry_actions_on_both_activations() => _journal.Actions.ShouldEqual(["Active.entry", "Active.running", "Active.entry", "Active.running"]);
    [Fact] void should_not_read_entry_storage() => _storage.Reads.ShouldEqual(0);
    [Fact] void should_not_write_entry_storage() => _storage.Recorded.ShouldBeNull();
}
