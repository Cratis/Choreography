// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_activating_directly_in_a_new_state : given.a_subscription_with_recorded_entries
{
    async Task Establish()
    {
        await RecordActive();
        _model = new(typeof(SubscriptionMachine.Paused));
    }

    async Task Because()
    {
        await Activate(byDelivery: true);
        await Deliver<OrderEscalated>(5);
    }

    [Fact] void should_enter_once_before_running() => _journal.Actions.ShouldEqual(["Paused.entry", "Paused.running"]);
    [Fact] void should_record_the_causing_event() => _storage.Recorded!.EventSequenceNumber.ShouldEqual(5L);
}
