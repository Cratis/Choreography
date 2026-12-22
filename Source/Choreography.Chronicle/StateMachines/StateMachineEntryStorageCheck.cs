// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orleans.Storage;

namespace Cratis.Choreography.Chronicle.StateMachines;

/// <summary>
/// Requires the entries provider before the silo begins serving calls when recording is enabled.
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
        if (options.Value.RecordEntries && services.GetKeyedService<IGrainStorage>(WellKnownGrainStorageProviders.StateMachineEntries) is null)
        {
            throw new StateMachineEntryStorageIsNotConfigured();
        }

        return Task.CompletedTask;
    }
}
