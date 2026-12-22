// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.AspNetCore.Builder;
using Orleans.Storage;

namespace Cratis.Choreography.Hosting.for_CratisChoreographyOptions;

public class when_adding_the_silo_locally_with_state_machine_entries : Specification
{
    bool _registered;

    void Because()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddCratisChoreography(new CratisChoreographyOptions { Clustering = ClusteringMode.Localhost, Storage = GrainStorageMode.InMemory, StateMachineEntries = true });
        _registered = builder.Services.Any(service =>
            service.ServiceType == typeof(IGrainStorage) && Equals(service.ServiceKey, WellKnownGrainStorageProviders.StateMachineEntries));
    }

    [Fact] void should_register_storage_for_entries() => _registered.ShouldBeTrue();
}
