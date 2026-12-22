// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_declared_transition_fails_after_taking_over_a_delivery : given.a_delivery_interrupted_beyond_the_model_state
{
    Exception? _error;

    protected override async Task Interrupt()
    {
        _journal.OnEntry = FailWhenRecorded<SubscriptionMachine.Active>();
        await Catch.Exception(() => Deliver<LineAdded>(1));
        _journal.OnEntry = FailWhenRecorded<SubscriptionMachine.Paused>();
        await Activate();
        _error = await Catch.Exception(() => Deliver<OrderCancelled>(2));
    }

    async Task Because() => await Deliver<OrderCancelled>(2);

    [Fact] void should_fail_after_recording_the_state_before_the_transition()
    {
        _error.ShouldBeOfExactType<InvalidOperationException>();
        _recordedStateBeforeRetry.ShouldEqual(typeof(SubscriptionMachine.Paused).FullName);
    }

    [Fact] void should_continue_from_the_recorded_state_and_take_the_transition() => _journal.Actions.ShouldEqual(["Paused.running", "Paused.exit", "Cancelled.entry", "Cancelled.running"]);
    [Fact] void should_record_the_target_state() => _storage.Recorded!.State.ShouldEqual(typeof(SubscriptionMachine.Cancelled).FullName);
    [Fact] void should_finish_the_delivery() => _storage.Recorded!.DeliveryFinished.ShouldBeTrue();
}
