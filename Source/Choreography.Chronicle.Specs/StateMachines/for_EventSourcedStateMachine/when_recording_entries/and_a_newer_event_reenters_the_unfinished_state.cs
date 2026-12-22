// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_newer_event_reenters_the_unfinished_state : given.an_entry_whose_delivery_never_returns
{
    async Task Because() => await ReactivateAndDeliverNewer<OrderPlaced>();

    [Fact] void should_continue_and_then_reenter() => _journal.Actions.ShouldEqual(["Active.running", "Active.exit", "Active.entry", "Active.running"]);
}
