// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_running_action_fails_after_the_declared_transition : given.a_delivery_interrupted_beyond_the_model_state
{
    protected override async Task Interrupt()
    {
        await Deliver<LineAdded>(1);
        _journal.OnRunning = FailWhenRecorded<SubscriptionMachine.Cancelled>();
        await Catch.Exception(() => Deliver<OrderCancelled>(2));
    }

    async Task Because() => await Deliver<OrderCancelled>(2);

    [Fact] void should_only_run_the_running_actions_again() => _journal.Actions.ShouldEqual(["Cancelled.running"]);
    [Fact] void should_keep_the_target_state() => _storage.Recorded!.State.ShouldEqual(typeof(SubscriptionMachine.Cancelled).FullName);
    [Fact] void should_finish_the_delivery() => _storage.Recorded!.DeliveryFinished.ShouldBeTrue();
}
