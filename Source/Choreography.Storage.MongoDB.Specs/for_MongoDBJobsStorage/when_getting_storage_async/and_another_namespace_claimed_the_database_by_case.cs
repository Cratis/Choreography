// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_another_namespace_claimed_the_database_by_case : given.a_jobs_storage
{
    NamespaceCollisionRefused _refusal;

    protected override IReadOnlyList<string> ExistingDatabases => ["app+jobs+Acme"];

    private protected override IReadOnlyList<NamespaceRecord> ExistingRecords => [new("app", "Acme", Adopted: false)];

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
        () => _storage.GetForAsync("app", "acme").AsTask());

    [Fact]
    void should_refuse_with_both_spellings()
    {
        _refusal.Scope.ShouldEqual("app");
        _refusal.Namespace.ShouldEqual("acme");
        _refusal.OtherScope.ShouldEqual("app");
        _refusal.OtherNamespace.ShouldEqual("Acme");
        _refusal.Database.ShouldEqual("app+jobs+Acme");
    }

    [Fact] void should_name_the_database_name_resolver() => _refusal.Message.ShouldContain(nameof(MongoDBJobsStorageOptions.DatabaseNameResolver));

    [Fact] async Task should_not_record_the_namespace() =>
        (await _namespaceRecords.For("app+jobs+Acme").ReadAll(CancellationToken.None)).ShouldEqual(ExistingRecords);
}
