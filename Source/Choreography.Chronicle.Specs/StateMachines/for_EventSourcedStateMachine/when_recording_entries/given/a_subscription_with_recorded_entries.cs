// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;
using Cratis.Chronicle.ReadModels;
using Microsoft.Extensions.Options;
using Orleans.Storage;
using Orleans.TestKit;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries.given;

public abstract class a_subscription_with_recorded_entries : Specification
{
    static readonly StateMachineKey _key = new("some-store", "tenant-a", "subscription-1");

    protected Subscription? _model;
    protected SubscriptionMachine _machine;
    protected EntryStorageForTesting _storage = new();
    protected SubscriptionJournal _journal = new();
    protected EventSourcedStateMachinesOptions _options = new() { RecordEntries = true };
    EventStoresForTesting _stores;
    TestKitSilo _silo;

    void Establish()
    {
        _stores = new();
        _stores.For("tenant-a").ReadModels.GetInstanceById<Subscription>(Arg.Any<ReadModelKey>()).Returns(_ => _model!);
    }

    protected int RetirementRequests() => _silo.GrainRuntime.Mock.Invocations.Count(call => call.Method.Name == nameof(IGrainRuntime.DeactivateOnIdle));

    protected async Task Activate(bool byDelivery = false)
    {
        _silo = new();
        _silo.AddService(_stores.Provider);
        _silo.AddService(_journal);
        _silo.AddService<IOptions<EventSourcedStateMachinesOptions>>(Options.Create(_options));
        _silo.ServiceProvider.AddKeyedService<IGrainStorage>(WellKnownGrainStorageProviders.StateMachineEntries, _storage);
        if (byDelivery)
        {
            StateMachineDelivery.Set(typeof(SubscriptionMachine), _key);
        }

        try
        {
            _machine = await _silo.CreateGrainAsync<SubscriptionMachine>(_key.ToString());
        }
        finally
        {
            StateMachineDelivery.Clear();
        }
    }

    protected Task Deliver<TEvent>(ulong number) =>
        _machine.Refresh(StateMachineRefresh.For(typeof(TEvent), EventContexts.For<TEvent>("tenant-a", "subscription-1", number)));

    protected async Task RecordActive()
    {
        _model = new(typeof(SubscriptionMachine.Active));
        await Activate(byDelivery: true);
        await Deliver<OrderApproved>(3);
        _journal.Actions.Clear();
        _journal.EntryKeys.Clear();
        _journal.ModelChanges = 0;
    }

    protected async Task Pause()
    {
        _model = new(typeof(SubscriptionMachine.Paused));
        await Deliver<OrderEscalated>(5);
    }
}
