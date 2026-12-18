// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_two_silos_claim_an_empty_database_at_once : given.a_jobs_storage
{
    JobsStorage _first;
    NamespaceCollisionRefused _refusal;

    protected override Func<string, string, string>? Resolver => (_, _) => "shared-jobs";

    protected override ITenancy Tenancy
    {
        get
        {
            var tenancy = Substitute.For<ITenancy>();
            tenancy.TenantFor("app", Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
            return tenancy;
        }
    }

    void Establish() => _namespaceRecords.ReadsMissWrites = true;

    async Task Because()
    {
        _first = await _storage.GetForAsync("app", "first");
        _refusal = await Assert.ThrowsAsync<NamespaceCollisionRefused>(() => AnotherSilo().GetForAsync("app", "second").AsTask());
    }

    [Fact] void should_serve_the_first_claim() => _first.ShouldNotBeNull();
    [Fact] void should_refuse_the_second_tenant() => _refusal.OtherNamespace.ShouldEqual("first");
    [Fact] void should_keep_the_first_owner() => _namespaceRecords.OwnerOf("shared-jobs").ShouldEqual(new DatabaseOwner("app", "first"));
}
