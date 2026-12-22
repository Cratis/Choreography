// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries.given;

public abstract class an_entry_whose_delivery_never_returns : a_subscription_with_recorded_entries
{
    protected string[] _activationActions;

    async Task Establish()
    {
        _journal.OnEntry = () => _storage.Recorded is null ? Task.CompletedTask : throw new InvalidOperationException();
        _model = new(typeof(SubscriptionMachine.Active), PauseOnRunning: true);
        await Activate(byDelivery: true);
        await Catch.Exception(() => Deliver<LineAdded>(1));
        _journal.OnEntry = () => Task.CompletedTask;
        _journal.Actions.Clear();
        _journal.EntryKeys.Clear();
    }

    protected async Task ReactivateAndDeliverNewer<TEvent>(bool pauseOnRunning = false)
    {
        _model = new(typeof(SubscriptionMachine.Active), pauseOnRunning);
        await Activate();
        _activationActions = [.. _journal.Actions];
        await Deliver<TEvent>(2);
    }
}
