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
public class when_two_silos_claim_an_empty_database_at_once : Specification
{
    readonly string _scope = $"race-{Guid.NewGuid():N}";
    readonly IMongoClient _client = new MongoClient(JobsClusterFixture.ConnectionString);
    ServiceProvider _services;
    IServiceProvider _fixtureServices;
    Exception?[] _outcomes = [];

    void Establish()
    {
        _fixtureServices = JobsClusterFixture.Shared.Services;
        var tenancy = Substitute.For<ITenancy>();
        tenancy.TenantFor(_scope, Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
        _services = new ServiceCollection().AddSingleton(tenancy).BuildServiceProvider();
    }

    /// <summary>
    /// Both cases at once: the same database name, and names that differ only by case.
    /// </summary>
    async Task Because() => _outcomes = await Task.WhenAll(
        Claim("first", sameName: true),
        Claim("second", sameName: true),
        Claim("Acme", sameName: false),
        Claim("acme", sameName: false));

    [Fact] void should_admit_exactly_one_tenant_to_the_shared_name() => _outcomes[..2].Count(outcome => outcome is null).ShouldEqual(1);
    [Fact] void should_refuse_the_other_tenant_for_the_shared_name() => _outcomes[..2].Count(outcome => outcome is NamespaceCollisionRefused).ShouldEqual(1);
    [Fact] void should_admit_exactly_one_casing() => _outcomes[2..].Count(outcome => outcome is null).ShouldEqual(1);
    [Fact] void should_refuse_the_other_casing() => _outcomes[2..].Count(outcome => outcome is NamespaceCollisionRefused).ShouldEqual(1);

    async Task Destroy()
    {
        await _services.DisposeAsync();
        await _client.DropDatabaseAsync(SharedName, CancellationToken.None);
        await _client.DropDatabaseAsync(DatabaseNames.ForJobs(_scope, "Acme"), CancellationToken.None);
    }

    string SharedName => DatabaseNames.ForJobs(_scope, "shared");

    async Task<Exception?> Claim(string @namespace, bool sameName)
    {
        var options = new MongoDBJobsStorageOptions();
        if (sameName)
        {
            options.DatabaseNameResolver = (_, _) => SharedName;
        }

        // Each silo has its own client and storage, so nothing is shared in memory.
        var storage = new MongoDBJobsStorage(
            new MongoClient(JobsClusterFixture.ConnectionString),
            _fixtureServices.GetRequiredService<IJobTypes>(),
            _fixtureServices.GetRequiredService<ICustomSerializers>(),
            Options.Create(options),
            NullLoggerFactory.Instance,
            _services);
        return await Record.ExceptionAsync(() => storage.GetForAsync(_scope, @namespace).AsTask());
    }
}
