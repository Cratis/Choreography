// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Choreography.Storage.Specs.Jobs.given;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs;

public class for_JobStepDispatchStorage : step_dispatch_contract
{
    readonly string _databaseName = $"choreography-dispatch-specs-{Guid.NewGuid():N}";
    MongoClient? _client;
    IJobStepDispatchStorage? _dispatch;

    protected override IJobStepDispatchStorage Dispatch => _dispatch ??= Create();

    Task Because() => Exercise();

    async Task Destroy()
    {
        if (_client is not null)
        {
            await _client.DropDatabaseAsync(_databaseName);
            _client.Dispose();
        }
    }

    IJobStepDispatchStorage Create()
    {
        ConventionPacks.EnsureRegistered();
        BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        var port = int.TryParse(Environment.GetEnvironmentVariable("CRATIS_CHOREOGRAPHY_SPECS_MONGO_PORT"), out var localPort) ? localPort : 27017;
        _client = new(new MongoClientSettings { Server = new("127.0.0.1", port), ServerSelectionTimeout = TimeSpan.FromSeconds(5) });
        return new JobStepDispatchStorage(_client.GetDatabase(_databaseName), TransientRetry.Default);
    }
}
