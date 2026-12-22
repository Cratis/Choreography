// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;
using Orleans.Storage;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_another_activation_wins_the_write : given.a_subscription_with_recorded_entries
{
    Exception? _error;

    async Task Establish()
    {
        await RecordActive();
        _journal.OnEntry = () =>
        {
            _storage.ReplaceRecord(typeof(SubscriptionMachine.Active), 7);
            return Task.CompletedTask;
        };
    }

    async Task Because() => _error = await Catch.Exception(Pause);

    [Fact] void should_retire_the_failed_activation() => RetirementRequests().ShouldEqual(1);
    [Fact] void should_propagate_the_concurrency_failure() => _error.ShouldBeOfExactType<InconsistentStateException>();
    [Fact] void should_keep_the_winning_record() => _storage.Recorded!.EventSequenceNumber.ShouldEqual(7L);
}
