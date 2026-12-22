// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orleans.Concurrency;
using Orleans.Storage;

namespace Cratis.Choreography.Chronicle.StateMachines.for_StateMachineEntryStorageCheck.given;

public abstract class a_silo_with_a_reentrant_machine : Specification
{
    protected Exception? _error;

    protected async Task Start(bool recordEntries)
    {
        var options = new EventSourcedStateMachinesOptions { Discover = false, RecordEntries = recordEntries };
        options.StateMachines.Add(typeof(InheritsReentrancy));
        await using var services = new ServiceCollection()
            .AddKeyedSingleton<IGrainStorage, EntryStorageForTesting>(WellKnownGrainStorageProviders.StateMachineEntries)
            .BuildServiceProvider();
        var check = new StateMachineEntryStorageCheck(services, Options.Create(options));
        var lifecycle = Substitute.For<ISiloLifecycle>();
        ILifecycleObserver observer = null!;
        using var subscription = Substitute.For<IDisposable>();
        lifecycle.Subscribe(Arg.Any<string>(), Arg.Any<int>(), Arg.Do<ILifecycleObserver>(value => observer = value)).Returns(subscription);
        check.Participate(lifecycle);
        _error = await Catch.Exception(() => observer.OnStart(CancellationToken.None));
    }

    [Reentrant]
    public abstract class ReentrantMachine(SubscriptionJournal journal) : SubscriptionMachine(journal);

    public class InheritsReentrancy(SubscriptionJournal journal) : ReentrantMachine(journal);
}
