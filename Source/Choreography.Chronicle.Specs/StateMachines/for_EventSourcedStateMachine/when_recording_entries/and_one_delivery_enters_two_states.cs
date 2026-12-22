// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_one_delivery_enters_two_states : given.a_subscription_with_recorded_entries
{
    async Task Establish()
    {
        _model = new(typeof(SubscriptionMachine.Active), PauseOnRunning: true);
        await Activate(byDelivery: true);
    }

    async Task Because() => await Deliver<LineAdded>(1);

    [Fact] void should_complete_both_entries() => _journal.Actions.ShouldEqual(["Active.entry", "Active.running", "Active.exit", "Paused.entry", "Paused.running"]);
    [Fact] void should_only_write_one_record() => _storage.Writes.ShouldEqual(1);
    [Fact] void should_record_the_last_state() => _storage.Recorded!.State.ShouldEqual(typeof(SubscriptionMachine.Paused).FullName);
}
