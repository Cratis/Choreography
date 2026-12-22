// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_delivery_overlaps_an_application_transition : given.a_subscription_with_recorded_entries
{
    readonly TaskCompletionSource _entering = new();
    Exception? _error;

    async Task Establish()
    {
        await RecordActive();
        _journal.OnEntry = () => _entering.Task;
    }

    async Task Because()
    {
        var transition = _machine.TransitionTo<SubscriptionMachine.Paused>();
        _error = await Catch.Exception(() => Deliver<OrderPlaced>(5));
        _entering.SetResult();
        await transition;
    }

    [Fact] void should_refuse_the_delivery() => _error.ShouldBeOfExactType<StateMachineIsBusy>();
    [Fact] void should_complete_only_the_application_transition() => _journal.Actions.ShouldEqual(["Active.exit", "Paused.entry", "Paused.running"]);
    [Fact] void should_not_retire_the_activation() => RetirementRequests().ShouldEqual(0);
}
