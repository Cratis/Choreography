// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_upgrading_without_a_record_on_a_call : given.a_subscription_with_recorded_entries
{
    void Establish() => _model = new(typeof(SubscriptionMachine.Active));

    async Task Because()
    {
        await Activate();
        await Activate();
    }

    [Fact] void should_enter_only_on_the_first_activation() => _journal.Actions.ShouldEqual(["Active.entry", "Active.running", "Active.running"]);
    [Fact] void should_have_no_entry_key() => _journal.EntryKeys.Single().ShouldBeNull();
    [Fact] void should_record_the_state_without_a_sequence_number() => _storage.Recorded!.EventSequenceNumber.ShouldBeNull();
}
