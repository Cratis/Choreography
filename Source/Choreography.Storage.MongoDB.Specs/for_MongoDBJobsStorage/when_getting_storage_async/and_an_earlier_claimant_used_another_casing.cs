// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_an_earlier_claimant_used_another_casing : given.a_jobs_storage
{
    NamespaceCollisionRefused _refusal;
    JobsStorage _owner;

    /// <summary>
    /// The database was created empty under 'Acme', then 'acme' claimed it first and wrote its jobs.
    /// </summary>
    protected override IReadOnlyList<string> ExistingDatabases => ["app+jobs+Acme"];

    protected override bool HoldsJobs => true;

    private protected override IReadOnlyList<NamespaceRecord> ExistingRecords => [new("app", "acme", Adopted: false)];

    protected override ITenancy Tenancy
    {
        get
        {
            var tenancy = Substitute.For<ITenancy>();
            tenancy.TenantFor("app", Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
            return tenancy;
        }
    }

    async Task Because()
    {
        _refusal = await Assert.ThrowsAsync<NamespaceCollisionRefused>(() => _storage.GetForAsync("app", "Acme").AsTask());
        _owner = await _storage.GetForAsync("app", "acme");
    }

    [Fact] void should_refuse_the_namespace_spelled_like_the_database() => _refusal.OtherNamespace.ShouldEqual("acme");
    [Fact] void should_serve_the_earlier_claimant() => _owner.ShouldNotBeNull();
    [Fact] void should_record_the_earlier_claimant_as_owner() => _namespaceRecords.OwnerOf("app+jobs+Acme").ShouldEqual(new DatabaseOwner("app", "acme"));
}
