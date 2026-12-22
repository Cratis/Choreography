// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_transitioning_to_the_same_state : given.a_subscription_with_recorded_entries
{
    async Task Establish() => await RecordActive();

    async Task Because() => await Deliver<OrderPlaced>(5);

    [Fact] void should_exit_and_reenter() => _journal.Actions.ShouldEqual(["Active.exit", "Active.entry", "Active.running"]);
}
