// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_restarting_in_the_recorded_state : given.a_subscription_with_recorded_entries
{
    async Task Establish() => await RecordActive();

    async Task Because() => await Activate();

    [Fact] void should_only_run_the_running_actions() => _journal.Actions.ShouldEqual(["Active.running"]);
}
