// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines.for_StateMachineEntryStorageCheck;

public class when_recording_with_a_reentrant_machine : given.a_silo_with_a_reentrant_machine
{
    async Task Because() => await Start(recordEntries: true);

    [Fact] void should_refuse_startup() => _error.ShouldBeOfExactType<ReentrantStateMachineCannotRecordEntries>();
}
