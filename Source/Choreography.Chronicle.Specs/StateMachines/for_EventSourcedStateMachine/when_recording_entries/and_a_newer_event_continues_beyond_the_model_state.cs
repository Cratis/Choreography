// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_newer_event_continues_beyond_the_model_state : given.a_delivery_interrupted_beyond_the_model_state
{
    protected override async Task Interrupt()
    {
        _journal.OnRunning = FailWhenRecorded<SubscriptionMachine.Paused>();
        await Catch.Exception(() => Deliver<LineAdded>(1));
    }

    async Task Because() => await Deliver<OrderCancelled>(2);

    [Fact] void should_have_recorded_the_state_the_actions_moved_to() => _recordedStateBeforeRetry.ShouldEqual(typeof(SubscriptionMachine.Paused).FullName);
    [Fact] void should_continue_from_the_recorded_state_and_take_the_transition() => _journal.Actions.ShouldEqual(["Paused.running", "Paused.exit", "Cancelled.entry", "Cancelled.running"]);
    [Fact] void should_record_the_target_state() => _storage.Recorded!.State.ShouldEqual(typeof(SubscriptionMachine.Cancelled).FullName);
}
