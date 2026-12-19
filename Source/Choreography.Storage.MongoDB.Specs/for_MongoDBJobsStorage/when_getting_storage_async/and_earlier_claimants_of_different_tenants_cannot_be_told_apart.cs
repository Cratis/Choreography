// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_earlier_claimants_of_different_tenants_cannot_be_told_apart : given.a_jobs_storage
{
    NamespaceCollisionRefused _refusal;

    protected override IReadOnlyList<string> ExistingDatabases => ["app+jobs+Acme"];

    protected override bool HoldsJobs => true;

    /// <summary>
    /// Two claims raced on the empty database before owners were recorded; only one of them may have written jobs.
    /// </summary>
    private protected override IReadOnlyList<NamespaceRecord> ExistingRecords => [new("app", "acme", Adopted: false), new("app", "Acme", Adopted: false)];

    protected override ITenancy Tenancy
    {
        get
        {
            var tenancy = Substitute.For<ITenancy>();
            tenancy.TenantFor("app", Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
            return tenancy;
        }
    }

    async Task Because() => _refusal = await Assert.ThrowsAsync<NamespaceCollisionRefused>(() => _storage.GetForAsync("app", "Acme").AsTask());

    [Fact] void should_refuse_even_the_namespace_spelled_like_the_database() => _refusal.OtherNamespace.ShouldEqual("acme");
    [Fact] void should_not_record_an_owner() => _namespaceRecords.OwnerOf("app+jobs+Acme").ShouldBeNull();
}
