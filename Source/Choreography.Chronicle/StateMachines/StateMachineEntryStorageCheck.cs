// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Types;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orleans.Concurrency;
using Orleans.Storage;

namespace Cratis.Choreography.Chronicle.StateMachines;

/// <summary>
/// Checks the entry recording requirements before the silo begins serving calls.
/// </summary>
/// <param name="services">The silo's services.</param>
/// <param name="options">The event-sourced state machine options.</param>
internal sealed class StateMachineEntryStorageCheck(IServiceProvider services, IOptions<EventSourcedStateMachinesOptions> options) : ILifecycleParticipant<ISiloLifecycle>
{
    /// <inheritdoc/>
    public void Participate(ISiloLifecycle lifecycle) =>
        lifecycle.Subscribe(nameof(StateMachineEntryStorageCheck), ServiceLifecycleStage.ApplicationServices, CheckStorage);

    Task CheckStorage(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.RecordEntries)
        {
            return Task.CompletedTask;
        }

        if (services.GetKeyedService<IGrainStorage>(WellKnownGrainStorageProviders.StateMachineEntries) is null)
        {
            throw new StateMachineEntryStorageIsNotConfigured();
        }

        var reentrant = settings.GetStateMachineTypes(services.GetService<ITypes>())
            .FirstOrDefault(type => type.IsDefined(typeof(ReentrantAttribute), inherit: true));
        if (reentrant is not null)
        {
            throw new ReentrantStateMachineCannotRecordEntries(reentrant);
        }

        return Task.CompletedTask;
    }
}
