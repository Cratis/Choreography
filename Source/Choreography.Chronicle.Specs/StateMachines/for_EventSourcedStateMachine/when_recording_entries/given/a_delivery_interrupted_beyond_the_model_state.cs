// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries.given;

public abstract class a_delivery_interrupted_beyond_the_model_state : a_subscription_with_recorded_entries
{
    protected string? _recordedStateBeforeRetry;

    async Task Establish()
    {
        _model = new(typeof(SubscriptionMachine.Active), PauseOnRunning: true);
        await Activate(byDelivery: true);
        await Interrupt();
        _recordedStateBeforeRetry = _storage.Recorded?.State;
        _journal.OnEntry = () => Task.CompletedTask;
        _journal.OnRunning = () => Task.CompletedTask;
        _journal.Actions.Clear();
        _journal.EntryKeys.Clear();
        await Activate();
    }

    protected abstract Task Interrupt();

    protected Func<Task> FailWhenRecorded<TState>() => () =>
        _storage.Recorded?.State == typeof(TState).FullName ? throw new InvalidOperationException() : Task.CompletedTask;
}
