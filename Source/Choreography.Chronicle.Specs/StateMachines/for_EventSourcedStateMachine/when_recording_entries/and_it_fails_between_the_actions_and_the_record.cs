// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_it_fails_between_the_actions_and_the_record : given.a_subscription_with_recorded_entries
{
    Exception? _error;
    int _retirements;

    async Task Establish()
    {
        await RecordActive();
        _storage.FailNextWrite = true;
        _error = await Catch.Exception(Pause);
        _retirements = RetirementRequests();
        await Activate(byDelivery: true);
    }

    async Task Because() => await Deliver<OrderEscalated>(5);

    [Fact] void should_retire_the_failed_activation() => _retirements.ShouldEqual(1);
    [Fact] void should_fail_the_first_delivery() => _error.ShouldBeOfExactType<InvalidOperationException>();
    [Fact] void should_retry_the_entry_with_the_same_key() => _journal.EntryKeys.ShouldEqual([_journal.EntryKeys[0], _journal.EntryKeys[0]]);
    [Fact] void should_record_the_successful_entry() => _storage.Recorded!.State.ShouldEqual(typeof(SubscriptionMachine.Paused).FullName);
}
