// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_the_first_event_is_delivered : given.a_subscription_with_recorded_entries
{
    async Task Establish()
    {
        _model = new(typeof(SubscriptionMachine.Active));
        await Activate(byDelivery: true);
    }

    async Task Because() => await Deliver<OrderApproved>(1);

    [Fact] void should_enter_once_with_the_delivered_number_in_the_key() =>
        _journal.EntryKeys.Single().ShouldEqual($"{_machine.Identity.Type}/{_machine.Identity.Key}/{typeof(SubscriptionMachine.Active).FullName}/1");
}
