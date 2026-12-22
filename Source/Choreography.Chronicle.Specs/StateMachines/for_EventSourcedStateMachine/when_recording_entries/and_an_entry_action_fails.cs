// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_an_entry_action_fails : given.a_subscription_with_recorded_entries
{
    Exception? _error;
    int _retirements;
    long? _recordAfterFailure;

    async Task Establish()
    {
        await RecordActive();
        _journal.OnEntry = () => throw new InvalidOperationException();
        _error = await Catch.Exception(Pause);
        _retirements = RetirementRequests();
        _recordAfterFailure = _storage.Recorded!.EventSequenceNumber;
        _journal.OnEntry = () => Task.CompletedTask;
        await Activate(byDelivery: true);
    }

    async Task Because() => await Deliver<OrderEscalated>(5);

    [Fact] void should_retire_the_failed_activation() => _retirements.ShouldEqual(1);
    [Fact] void should_fail_the_first_delivery() => _error.ShouldNotBeNull();
    [Fact] void should_not_record_the_failed_attempt() => _recordAfterFailure.ShouldEqual(3L);
    [Fact] void should_rerun_entry_actions_then_run() => _journal.Actions.ShouldEqual(["Active.exit", "Paused.entry", "Paused.entry", "Paused.running"]);
    [Fact] void should_record_the_successful_delivery() => _storage.Recorded!.EventSequenceNumber.ShouldEqual(5L);
}
