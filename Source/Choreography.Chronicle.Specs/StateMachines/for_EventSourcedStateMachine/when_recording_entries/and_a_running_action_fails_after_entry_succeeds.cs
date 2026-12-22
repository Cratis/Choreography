// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_running_action_fails_after_entry_succeeds : given.a_subscription_with_recorded_entries
{
    Exception? _error;
    int _writesBeforeRetry;

    async Task Establish()
    {
        _model = new(typeof(SubscriptionMachine.Active));
        await Activate(byDelivery: true);
        _journal.OnRunning = () => throw new InvalidOperationException();
    }

    async Task Because()
    {
        _error = await Catch.Exception(() => Deliver<LineAdded>(1));
        _writesBeforeRetry = _storage.Writes;
        _journal.OnRunning = () => Task.CompletedTask;
        await Activate(byDelivery: true);
        await Deliver<LineAdded>(1);
    }

    [Fact] void should_propagate_the_failure() => _error.ShouldBeOfExactType<InvalidOperationException>();
    [Fact] void should_not_record_the_incomplete_delivery() => _writesBeforeRetry.ShouldEqual(0);
    [Fact] void should_repeat_entry_with_the_same_key()
    {
        var key = $"{_machine.Identity.Type}/{_machine.Identity.Key}/{typeof(SubscriptionMachine.Active).FullName}/1";
        _journal.EntryKeys.ShouldEqual([key, key]);
    }
}
