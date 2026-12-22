// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_newer_event_follows_an_unfinished_delivery : given.an_entry_whose_delivery_never_returns
{
    async Task Because() => await ReactivateAndDeliverNewer<LineAdded>();

    [Fact] void should_wait_on_activation() => _activationActions.ShouldBeEmpty();
    [Fact] void should_continue_without_repeating_the_entry() => _journal.Actions.ShouldEqual(["Active.running"]);
    [Fact] void should_keep_the_recorded_number() => _storage.Recorded!.EventSequenceNumber.ShouldEqual(1L);
    [Fact] void should_finish_the_delivery() => _storage.Recorded!.DeliveryFinished.ShouldBeTrue();
}
