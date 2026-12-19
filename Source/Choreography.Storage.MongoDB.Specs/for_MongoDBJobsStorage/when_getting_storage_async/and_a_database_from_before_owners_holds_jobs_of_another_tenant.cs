// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_a_database_from_before_owners_holds_jobs_of_another_tenant : given.a_jobs_storage
{
    JobsStorage _owner;
    NamespaceCollisionRefused _refusal;

    protected override IReadOnlyList<string> ExistingDatabases => ["app+jobs+Acme"];

    protected override bool HoldsJobs => true;

    /// <summary>
    /// Before owners were recorded, the namespace spelled like the database was admitted to it as it already held jobs.
    /// </summary>
    private protected override IReadOnlyList<NamespaceRecord> ExistingRecords => [new("app", "Acme", Adopted: true)];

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
        _refusal = await Assert.ThrowsAsync<NamespaceCollisionRefused>(() => _storage.GetForAsync("app", "acme").AsTask());
        _owner = await _storage.GetForAsync("app", "Acme");
    }

    [Fact] void should_serve_the_namespace_spelled_like_the_database() => _owner.ShouldNotBeNull();
    [Fact] void should_refuse_the_other_tenant() => _refusal.OtherNamespace.ShouldEqual("Acme");
    [Fact] void should_record_the_owner() => _namespaceRecords.OwnerOf("app+jobs+Acme").ShouldEqual(new DatabaseOwner("app", "Acme"));
}
