// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries.given;

public abstract class a_delivery_that_fails_during_its_second_entry : a_subscription_with_recorded_entries
{
    Exception? _error;
    int _retirements;
    string[] _activationActions;
    string? _firstPausedKey;
    string? _recordedStateBeforeRetry;

    protected async Task FailAndRetry(bool failWrite, bool retryInActive, bool reselectActive = false)
    {
        _journal.OnEntry = () =>
        {
            if (_storage.Recorded?.State == typeof(SubscriptionMachine.Active).FullName)
            {
                if (!failWrite)
                {
                    throw new InvalidOperationException();
                }

                _storage.FailNextWrite = true;
            }

            return Task.CompletedTask;
        };

        _model = new(typeof(SubscriptionMachine.Active), PauseOnRunning: true);
        await Activate(byDelivery: true);
        _error = await Catch.Exception(() => DeliverEntryEvent(reselectActive));
        _retirements = RetirementRequests();
        _firstPausedKey = _journal.EntryKeys.Last();
        _recordedStateBeforeRetry = _storage.Recorded?.State;
        _journal.Actions.Clear();
        _journal.EntryKeys.Clear();
        _journal.OnEntry = () => Task.CompletedTask;

        _model = retryInActive ? _model : new(typeof(SubscriptionMachine.Paused));
        await Activate();
        _activationActions = [.. _journal.Actions];
        await DeliverEntryEvent(reselectActive);
        // Once the retry finishes, another delivery of the same number must not run any actions.
        await DeliverEntryEvent(reselectActive);
    }

    protected void ShouldResumeAtPaused(params string[] retryActions)
    {
        _error.ShouldBeOfExactType<InvalidOperationException>();
        _retirements.ShouldEqual(1);
        _recordedStateBeforeRetry.ShouldEqual(typeof(SubscriptionMachine.Active).FullName);
        _activationActions.ShouldBeEmpty();
        _journal.Actions.ShouldEqual(retryActions);
        _firstPausedKey.ShouldEqual($"{_machine.Identity.Type}/{_machine.Identity.Key}/{typeof(SubscriptionMachine.Paused).FullName}/1");
        _journal.EntryKeys.Single().ShouldEqual(_firstPausedKey);
        _storage.Recorded!.State.ShouldEqual(typeof(SubscriptionMachine.Paused).FullName);
    }

    Task DeliverEntryEvent(bool withDeclaredTransition) => withDeclaredTransition ? Deliver<OrderApproved>(1) : Deliver<LineAdded>(1);
}
