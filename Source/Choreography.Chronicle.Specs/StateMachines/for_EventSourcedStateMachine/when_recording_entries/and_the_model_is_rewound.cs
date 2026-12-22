// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_the_model_is_rewound : given.a_subscription_with_recorded_entries
{
    async Task Establish()
    {
        await RecordActive();
        await Pause();
        _journal.Actions.Clear();
        _model = new(typeof(SubscriptionMachine.Trial));
        await Activate();
        _model = new(typeof(SubscriptionMachine.Paused));
    }

    async Task Because() => await Deliver<LineAdded>(8);

    [Fact] void should_resume_the_recorded_state_without_entry() => _journal.Actions.ShouldEqual(["Paused.running"]);
}
