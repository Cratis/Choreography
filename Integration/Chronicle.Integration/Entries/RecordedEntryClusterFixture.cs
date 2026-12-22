// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.Integration.Documents;
using Cratis.Choreography.Chronicle.StateMachines;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Metadata;
using Orleans.Storage;
using Orleans.TestingHost;

namespace Cratis.Choreography.Chronicle.Integration.Entries;

public sealed class RecordedEntryClusterFixture : IDisposable
{
    public RecordedEntryClusterFixture()
    {
        Cluster = new TestClusterBuilder(2)
            .AddSiloBuilderConfigurator<RecordedEntryClusterConfigurator>()
            .AddClientBuilderConfigurator<RecordedEntryClusterConfigurator>()
            .Build();
        try
        {
            Cluster.Deploy();
        }
        catch
        {
            Cluster.Dispose();
            throw;
        }
    }

    public TestCluster Cluster { get; }

    public static IServiceProvider Services(SiloHandle silo) => ((InProcessSiloHandle)silo).SiloHost.Services;

    public static IDocumentLifecycle DocumentOn(SiloHandle silo, StateMachineKey key)
    {
        var services = Services(silo);
        return services.GetRequiredService<IGrainFactory>().GetGrain<IDocumentLifecycle>(DocumentId(silo, key));
    }

    public static GrainId DocumentId(SiloHandle silo, StateMachineKey key) => GrainId.Create(
        Services(silo).GetRequiredService<GrainTypeResolver>().GetGrainType(typeof(RecordedDocumentLifecycle)), key.ToString());

    internal static StateMachineEntries EntriesFor(SiloHandle silo, StateMachineKey key) => new(
        Services(silo).GetRequiredKeyedService<IGrainStorage>(WellKnownGrainStorageProviders.StateMachineEntries), DocumentId(silo, key).Type.ToString(), key);

    public static RecordingRegistrations RegistrationsOn(SiloHandle silo)
    {
        var registrations = new RecordingRegistrations();
        EventSourcedStateMachineRegistrar.Register(Services(silo), registrations);
        return registrations;
    }

    public void Dispose()
    {
        Cluster.StopAllSilos();
        Cluster.Dispose();
    }
}
