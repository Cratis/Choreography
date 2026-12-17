// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.MongoDB;
using Cratis.Choreography.Storage.MongoDB.Serialization;
using Cratis.Choreography.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBJobsStorage;

[Collection(JobsClusterCollection.Name)]
public class when_another_namespace_reaches_a_claimed_database : Specification
{
    readonly string _scope = $"claim-{Guid.NewGuid():N}";
    readonly IMongoClient _client = new MongoClient(JobsClusterFixture.ConnectionString);
    ServiceProvider _services;
    IServiceProvider _fixtureServices;
    Exception? _refusal;

    async Task Establish()
    {
        _fixtureServices = JobsClusterFixture.Shared.Services;
        var tenancy = Substitute.For<ITenancy>();
        tenancy.TenantFor(_scope, Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
        _services = new ServiceCollection().AddSingleton(tenancy).BuildServiceProvider();
        await NewStorage().GetForAsync(_scope, "Acme");
    }

    async Task Because() => _refusal = await Record.ExceptionAsync(() => NewStorage().GetForAsync(_scope, "acme").AsTask());

    [Fact] void should_refuse_it() => _refusal.ShouldBeOfExactType<NamespaceCollisionRefused>();

    async Task Destroy()
    {
        await _services.DisposeAsync();
        await _client.DropDatabaseAsync(DatabaseNames.ForJobs(_scope, "Acme"), CancellationToken.None);
    }

    MongoDBJobsStorage NewStorage() => new(
        _client,
        _fixtureServices.GetRequiredService<IJobTypes>(),
        _fixtureServices.GetRequiredService<ICustomSerializers>(),
        Options.Create(new MongoDBJobsStorageOptions()),
        NullLoggerFactory.Instance,
        _services);
}
