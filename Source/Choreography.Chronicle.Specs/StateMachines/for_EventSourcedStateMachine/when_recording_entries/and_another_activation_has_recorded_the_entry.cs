// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_another_activation_has_recorded_the_entry : given.a_subscription_with_recorded_entries
{
    async Task Establish()
    {
        await RecordActive();
        _storage.ReplaceRecord(typeof(SubscriptionMachine.Paused), 5);
    }

    async Task Because() => await Pause();

    [Fact] void should_not_repeat_actions() => _journal.Actions.ShouldBeEmpty();
}
