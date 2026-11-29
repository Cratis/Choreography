// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Serialization;

namespace Cratis.Choreography.Serialization.for_OneOfSerializer.given;

public class a_configured_orleans_serializer : Specification
{
    protected ServiceProvider _provider;
    protected Serializer _serializer;

    void Establish()
    {
        var options = new JsonSerializerOptions();
        var services = new ServiceCollection();
        services.AddSingleton(options);
        services.AddCratisChoreographySerializers();
        _provider = services.BuildServiceProvider();
        _serializer = _provider.GetRequiredService<Serializer>();
    }

    void Destroy() => _provider.Dispose();

    protected T RoundTrip<T>(T value) => _serializer.Deserialize<T>(_serializer.SerializeToArray(value)!)!;
}
