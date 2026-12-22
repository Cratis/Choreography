// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_an_entry_action_requests_a_transition_that_fails : given.a_subscription_with_recorded_entries
{
    Exception? _error;
    int _requests;
    int _retirements;
    bool _fail = true;

    async Task Establish()
    {
        _model = new(typeof(SubscriptionMachine.Active));
        await Activate(byDelivery: true);
        _journal.OnEntry = async () =>
        {
            if (_journal.Actions[^1] == "Active.entry")
            {
                _requests++;
                await _machine.TransitionTo<SubscriptionMachine.Paused>();
            }
            else if (_fail)
            {
                throw new InvalidOperationException();
            }
        };
    }

    async Task Because()
    {
        _error = await Catch.Exception(() => Deliver<LineAdded>(1));
        _retirements = RetirementRequests();
        _journal.Actions.Clear();
        _fail = false;
        await Activate(byDelivery: true);
        await Deliver<LineAdded>(1);
    }

    [Fact] void should_propagate_the_failure() => _error.ShouldBeOfExactType<InvalidOperationException>();
    [Fact] void should_retire_the_failed_activation() => _retirements.ShouldEqual(1);
    [Fact] void should_request_the_transition_again() => _requests.ShouldEqual(2);
    [Fact] void should_enter_the_requested_state_on_retry() => _journal.Actions.ShouldContain("Paused.entry");
}
