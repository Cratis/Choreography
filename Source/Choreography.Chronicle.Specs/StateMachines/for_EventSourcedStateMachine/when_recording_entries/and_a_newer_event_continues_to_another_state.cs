// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_newer_event_continues_to_another_state : given.an_entry_whose_delivery_never_returns
{
    async Task Because() => await ReactivateAndDeliverNewer<LineAdded>(pauseOnRunning: true);

    [Fact] void should_enter_the_other_state_once() => _journal.Actions.ShouldEqual(["Active.running", "Active.exit", "Paused.entry", "Paused.running"]);
    [Fact] void should_identify_the_entry_by_the_newer_event() => _journal.EntryKeys.Single().ShouldEqual($"{_machine.Identity.Type}/{_machine.Identity.Key}/{typeof(SubscriptionMachine.Paused).FullName}/2");
}
