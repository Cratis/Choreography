// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_the_second_entry_write_fails_with_retry_in_active : given.a_delivery_that_fails_during_its_second_entry
{
    async Task Because() => await FailAndRetry(failWrite: true, retryInActive: true, reselectActive: true);

    [Fact] void should_resume_at_the_failed_entry() => ShouldResumeAtPaused("Active.running", "Active.exit", "Paused.entry", "Paused.running");
}
