// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_upgrading_without_a_record_on_a_delivery : given.a_subscription_with_recorded_entries
{
    async Task Establish()
    {
        _model = new(typeof(SubscriptionMachine.Paused));
        await Activate(byDelivery: true);
    }

    async Task Because() => await Deliver<LineAdded>(30);

    [Fact] void should_enter_on_the_delivery() => _journal.Actions.ShouldEqual(["Paused.entry", "Paused.running"]);
    [Fact] void should_record_the_event() => _storage.Recorded!.EventSequenceNumber.ShouldEqual(30L);
}
