// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_a_legacy_owner_has_separate_jobs : given.a_jobs_storage
{
    const string Database = "app+jobs+Acme";
    JobsStorage _other;
    JobsStorage _owner;
    JobsStorage _alias;
    string[] _warningsBeforeOwner;

    protected override IReadOnlyList<string> ExistingDatabases => [Database];

    protected override Func<string, string, string> Resolver =>
        (scope, @namespace) => @namespace == "other" ? Database : DatabaseNames.ForJobs(scope, @namespace);

    protected override IReadOnlyList<string> SharedDatabases => [Database];

    protected override bool SeparateNamespaces => true;

    protected override bool HoldsJobs => true;

    protected override bool HoldsSeparateJobs => true;

    protected override IReadOnlyDictionary<string, LegacyJobsOwner> LegacyJobsOwners =>
        new Dictionary<string, LegacyJobsOwner>(StringComparer.Ordinal) { [Database] = new("app", "acme") };

    async Task Because()
    {
        _other = await _storage.GetForAsync("app", "other");
        await AnotherSilo().GetForAsync("app", "other");
        _warningsBeforeOwner = _logger.Entries.Where(entry => entry.Level == LogLevel.Warning).Select(entry => entry.Message).ToArray();
        _owner = await _storage.GetForAsync("app", "Acme");
        _alias = await _storage.GetForAsync("app", "acme");
        await AnotherSilo().GetForAsync("app", "Acme");
    }

    [Fact] void should_not_share_the_legacy_storage_with_the_other_namespace() => ReferenceEquals(_other, _owner).ShouldBeFalse();

    [Fact] void should_recognize_the_owner_under_the_database_spelling() => ReferenceEquals(_owner, _alias).ShouldBeTrue();

    [Fact]
    void should_warn_once_that_the_default_jobs_are_assigned_to_the_owner_even_before_the_owner_claims()
    {
        var warning = _warningsBeforeOwner.Single();
        warning.ShouldContain(Database);
        warning.ShouldContain("'acme'");
    }

    [Fact]
    void should_report_once_that_the_old_partition_is_no_longer_visible_to_its_owner() =>
        _logger.Entries.Count(entry => entry.Level == LogLevel.Error).ShouldEqual(1);
}
