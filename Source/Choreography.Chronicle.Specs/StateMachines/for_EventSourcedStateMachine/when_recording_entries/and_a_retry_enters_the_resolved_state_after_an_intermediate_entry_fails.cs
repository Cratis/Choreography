// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_retry_enters_the_resolved_state_after_an_intermediate_entry_fails : given.a_subscription_with_recorded_entries
{
    Exception? _error;
    long? _numberBeforeRetry;
    bool _fail = true;

    async Task Establish()
    {
        await RecordActive();
        _model = new(typeof(SubscriptionMachine.Cancelled));
        _journal.OnEntry = () =>
        {
            if (_journal.Actions[^1] != "Paused.entry")
            {
                return Task.CompletedTask;
            }

            return _fail ? throw new InvalidOperationException() : _machine.TransitionTo<SubscriptionMachine.Cancelled>();
        };
    }

    async Task Because()
    {
        _error = await Catch.Exception(() => Deliver<OrderEscalated>(5));
        _numberBeforeRetry = _storage.Recorded!.EventSequenceNumber;
        _fail = false;
        await Activate(byDelivery: true);
        await Deliver<OrderEscalated>(5);
    }

    [Fact] void should_fail_the_first_delivery_without_recording_it()
    {
        _error.ShouldBeOfExactType<InvalidOperationException>();
        _numberBeforeRetry.ShouldEqual(3L);
    }

    [Fact] void should_skip_the_intermediate_state_on_retry_and_enter_the_resolved_state_once()
    {
        _journal.Actions.ShouldEqual(["Active.exit", "Paused.entry", "Cancelled.entry", "Cancelled.running"]);
        _journal.EntryKeys[^1].ShouldEqual($"{_machine.Identity.Type}/{_machine.Identity.Key}/{typeof(SubscriptionMachine.Cancelled).FullName}/5");
    }

    [Fact] void should_record_the_completed_delivery()
    {
        _storage.Recorded!.State.ShouldEqual(typeof(SubscriptionMachine.Cancelled).FullName);
        _storage.Recorded!.EventSequenceNumber.ShouldEqual(5L);
    }
}
