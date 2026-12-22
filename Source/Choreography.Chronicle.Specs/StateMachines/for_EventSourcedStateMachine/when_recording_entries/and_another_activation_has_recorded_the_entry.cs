// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;
using Orleans.Storage;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_another_activation_has_recorded_the_entry : given.a_subscription_with_recorded_entries
{
    Exception? _error;
    int _retirements;
    string[] _staleActions;

    async Task Establish()
    {
        await RecordActive();
        _storage.ReplaceRecord(typeof(SubscriptionMachine.Paused), 5);
    }

    async Task Because()
    {
        _error = await Catch.Exception(Pause);
        _retirements = RetirementRequests();
        _staleActions = [.. _journal.Actions];

        await Activate(byDelivery: true);
        _journal.Actions.Clear();
        _model = new(typeof(SubscriptionMachine.Active));
        await Deliver<OrderPlaced>(7);
    }

    [Fact] void should_fail_and_retire_without_running_actions()
    {
        _error.ShouldBeOfExactType<InconsistentStateException>();
        _retirements.ShouldEqual(1);
        _staleActions.ShouldBeEmpty();
    }

    [Fact] async Task should_transition_from_paused_on_the_fresh_activation()
    {
        (await _machine.GetCurrentState()).ShouldBeOfExactType<SubscriptionMachine.Active>();
        _journal.Actions.ShouldEqual(["Paused.exit", "Active.entry", "Active.running"]);
        _journal.EntryKeys.Single().ShouldEqual($"{_machine.Identity.Type}/{_machine.Identity.Key}/{typeof(SubscriptionMachine.Active).FullName}/7");
    }
}
