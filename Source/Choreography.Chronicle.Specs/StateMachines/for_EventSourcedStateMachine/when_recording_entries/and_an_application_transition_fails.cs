// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_an_application_transition_fails : given.a_subscription_with_recorded_entries
{
    readonly InvalidOperationException _failure = new();
    Exception? _error;
    int _retirements;

    async Task Establish()
    {
        await RecordActive();
        _journal.OnEntry = () => throw _failure;
        _error = await Catch.Exception(_machine.TransitionTo<SubscriptionMachine.Paused>);
        _retirements = RetirementRequests();
        _journal.OnEntry = () => Task.CompletedTask;
    }

    async Task Because()
    {
        _model = new(typeof(SubscriptionMachine.Paused));
        await Activate(byDelivery: true);
        await Deliver<OrderEscalated>(5);
    }

    [Fact] void should_retire_the_activation_and_propagate_the_original_exception()
    {
        ReferenceEquals(_failure, _error).ShouldBeTrue();
        _retirements.ShouldEqual(1);
    }

    [Fact] void should_enter_again_on_the_delivery()
    {
        _journal.Actions.ShouldEqual(["Active.exit", "Paused.entry", "Paused.entry", "Paused.running"]);
        _journal.EntryKeys.ShouldEqual([null, $"{_machine.Identity.Type}/{_machine.Identity.Key}/{typeof(SubscriptionMachine.Paused).FullName}/5"]);
    }
}
