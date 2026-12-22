// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_an_application_transition_requests_another_transition : given.a_subscription_with_recorded_entries
{
    int _writesBeforeTransition;
    int _writesDuringLastEntry;

    async Task Establish()
    {
        await RecordActive();
        _writesBeforeTransition = _storage.Writes;
        _journal.OnEntry = () =>
        {
            if (_journal.Actions[^1] == "Active.entry")
            {
                return _machine.TransitionTo<SubscriptionMachine.Paused>();
            }

            _writesDuringLastEntry = _storage.Writes;
            return Task.CompletedTask;
        };
    }

    async Task Because() => await _machine.TransitionTo<SubscriptionMachine.Active>();

    [Fact] void should_only_record_after_both_transitions()
    {
        _writesDuringLastEntry.ShouldEqual(_writesBeforeTransition);
        _storage.Writes.ShouldEqual(_writesBeforeTransition + 1);
        _storage.Recorded!.State.ShouldEqual(typeof(SubscriptionMachine.Paused).FullName);
    }

    [Fact] void should_keep_the_recorded_delivery_number() => _storage.Recorded!.EventSequenceNumber.ShouldEqual(3L);
}
