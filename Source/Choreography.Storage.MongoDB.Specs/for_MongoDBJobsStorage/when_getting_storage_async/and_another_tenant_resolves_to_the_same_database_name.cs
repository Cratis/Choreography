// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_another_tenant_resolves_to_the_same_database_name : given.a_jobs_storage
{
    NamespaceCollisionRefused _refusal;

    protected override IReadOnlyList<string> ExistingDatabases => ["shared-jobs"];

    protected override Func<string, string, string>? Resolver => (_, _) => "shared-jobs";

    private protected override IReadOnlyList<NamespaceRecord> ExistingRecords => [new("app", "first", Adopted: false)];

    protected override ITenancy Tenancy
    {
        get
        {
            var tenancy = Substitute.For<ITenancy>();
            tenancy.TenantFor("app", Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
            return tenancy;
        }
    }

    async Task Because() => _refusal = await Assert.ThrowsAsync<NamespaceCollisionRefused>(
        () => _storage.GetForAsync("app", "second").AsTask());

    [Fact] void should_name_the_other_namespace() => _refusal.OtherNamespace.ShouldEqual("first");

    [Fact] void should_report_the_identical_requested_database() => _refusal.RequestedDatabase.ShouldEqual(_refusal.Database);
}
