// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_there_is_no_model_instance : given.a_subscription_with_recorded_entries
{
    async Task Because() => await Activate();

    [Fact] void should_run_no_actions() => _journal.Actions.ShouldBeEmpty();
    [Fact] void should_not_record_an_entry() => _storage.Recorded.ShouldBeNull();
}
