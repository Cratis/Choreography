// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_events_are_replayed : given.a_subscription_with_recorded_entries
{
    async Task Establish()
    {
        await RecordActive();
        await Deliver<OrderPlaced>(7);
        _journal.Actions.Clear();
        _journal.ModelChanges = 0;
    }

    async Task Because()
    {
        await Deliver<OrderApproved>(3);
        await Deliver<OrderEscalated>(5);
        await Deliver<OrderPlaced>(7);
    }

    [Fact] void should_skip_transitions_and_actions() => _journal.Actions.ShouldBeEmpty();
    [Fact] void should_still_notify_of_the_model_refreshes() => _journal.ModelChanges.ShouldEqual(3);
    [Fact] async Task should_remain_in_active() => (await _machine.GetCurrentState()).ShouldBeOfExactType<SubscriptionMachine.Active>();
}
