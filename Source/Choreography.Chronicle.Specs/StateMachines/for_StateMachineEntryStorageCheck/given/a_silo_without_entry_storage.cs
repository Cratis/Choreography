// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cratis.Choreography.Chronicle.StateMachines.for_StateMachineEntryStorageCheck.given;

public abstract class a_silo_without_entry_storage : Specification
{
    protected Exception? _error;

    protected async Task Start(bool recordEntries)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var check = new StateMachineEntryStorageCheck(services, Options.Create(new EventSourcedStateMachinesOptions { RecordEntries = recordEntries }));
        var lifecycle = Substitute.For<ISiloLifecycle>();
        ILifecycleObserver observer = null!;
        using var subscription = Substitute.For<IDisposable>();
        lifecycle.Subscribe(Arg.Any<string>(), Arg.Any<int>(), Arg.Do<ILifecycleObserver>(value => observer = value)).Returns(subscription);
        check.Participate(lifecycle);
        _error = await Catch.Exception(() => observer.OnStart(CancellationToken.None));
    }
}
