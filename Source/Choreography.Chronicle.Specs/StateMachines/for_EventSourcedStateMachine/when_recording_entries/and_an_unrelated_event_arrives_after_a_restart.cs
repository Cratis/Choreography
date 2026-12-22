// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_an_unrelated_event_arrives_after_a_restart : given.a_subscription_with_recorded_entries
{
    async Task Establish()
    {
        await RecordActive();
        await Activate(byDelivery: true);
    }

    async Task Because() => await Deliver<LineAdded>(4);

    [Fact] void should_record_the_completed_delivery() => _storage.Recorded!.EventSequenceNumber.ShouldEqual(4L);
    [Fact] void should_not_repeat_entry_actions() => _journal.EntryKeys.ShouldBeEmpty();
}
