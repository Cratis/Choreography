// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_query_activates_it_before_the_delivery : given.a_subscription_with_recorded_entries
{
    string[] _afterQuery;

    async Task Establish()
    {
        await RecordActive();
        _model = new(typeof(SubscriptionMachine.Paused));
        await Activate();
        _afterQuery = [.. _journal.Actions];
    }

    async Task Because() => await Deliver<OrderEscalated>(5);

    [Fact] void should_run_no_actions_before_delivery() => _afterQuery.ShouldBeEmpty();
    [Fact] void should_enter_once_after_delivery() => _journal.Actions.ShouldEqual(["Paused.entry", "Paused.running"]);
}
