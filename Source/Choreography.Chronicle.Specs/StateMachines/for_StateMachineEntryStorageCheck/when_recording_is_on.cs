// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines.for_StateMachineEntryStorageCheck;

public class when_recording_is_on : given.a_silo_without_entry_storage
{
    async Task Because() => await Start(recordEntries: true);

    [Fact] void should_fail_silo_startup() => _error.ShouldBeOfExactType<StateMachineEntryStorageIsNotConfigured>();
}
