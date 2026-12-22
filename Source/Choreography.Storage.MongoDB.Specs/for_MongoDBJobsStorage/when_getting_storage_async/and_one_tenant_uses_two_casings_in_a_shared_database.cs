// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Tenancy;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_one_tenant_uses_two_casings_in_a_shared_database : given.a_jobs_storage
{
    bool _sameStorage;

    protected override IReadOnlyList<string> ExistingDatabases => ["app+jobs+Acme"];

    protected override IReadOnlyList<string> SharedDatabases => ["app+jobs+acme"];

    protected override bool SeparateNamespaces => true;

    protected override ITenancy Tenancy
    {
        get
        {
            var tenancy = Substitute.For<ITenancy>();
            tenancy.TenantFor("app", Arg.Any<string>()).Returns("tenant-acme");
            return tenancy;
        }
    }

    async Task Because()
    {
        var first = await _storage.GetForAsync("app", "Acme");
        var second = await _storage.GetForAsync("app", "acme");
        _sameStorage = ReferenceEquals(first, second);
    }

    [Fact] void should_use_the_same_storage_for_both_casings() => _sameStorage.ShouldBeTrue();
}
