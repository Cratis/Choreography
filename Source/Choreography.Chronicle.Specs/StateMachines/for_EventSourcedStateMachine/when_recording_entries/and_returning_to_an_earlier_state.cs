// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_returning_to_an_earlier_state : given.a_subscription_with_recorded_entries
{
    async Task Because()
    {
        _model = new(typeof(SubscriptionMachine.Trial));
        await Activate(byDelivery: true);
        _model = new(typeof(SubscriptionMachine.Active));
        await Deliver<OrderApproved>(3);
        await Pause();
        _model = new(typeof(SubscriptionMachine.Active));
        await Deliver<OrderPlaced>(7);
    }

    [Fact] void should_enter_active_twice() => _journal.Actions.Count(action => action == "Active.entry").ShouldEqual(2);
    [Fact] void should_record_the_latest_entry() => _storage.Recorded!.EventSequenceNumber.ShouldEqual(7L);
}
