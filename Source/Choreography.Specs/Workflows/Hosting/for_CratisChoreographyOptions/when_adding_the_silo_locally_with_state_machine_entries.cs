// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Storage;

namespace Cratis.Choreography.Hosting.for_CratisChoreographyOptions;

public class when_adding_the_silo_locally_with_state_machine_entries : Specification
{
    IGrainStorage? _storage;

    void Because()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddCratisChoreography(new CratisChoreographyOptions { Clustering = ClusteringMode.Localhost, Storage = GrainStorageMode.InMemory, StateMachineEntries = true });
        using var provider = builder.Services.BuildServiceProvider();
        _storage = provider.GetKeyedService<IGrainStorage>(WellKnownGrainStorageProviders.StateMachineEntries);
    }

    [Fact] void should_register_memory_storage_for_entries() => _storage.ShouldBeOfExactType<MemoryGrainStorage>();
}
