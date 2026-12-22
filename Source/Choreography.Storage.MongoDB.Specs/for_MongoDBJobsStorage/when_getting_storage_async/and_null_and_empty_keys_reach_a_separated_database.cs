// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_storage_async;

public class and_null_and_empty_keys_reach_a_separated_database : given.a_jobs_storage
{
    JobsStorage _nullKey;
    JobsStorage _emptyKey;
    JobsStorage _otherNamespace;

    protected override Func<string, string, string> Resolver => (_, _) => "shared";

    protected override IReadOnlyList<string> SharedDatabases => ["shared"];

    protected override bool SeparateNamespaces => true;

    async Task Because()
    {
        _nullKey = await _storage.GetForAsync(null!, null!);
        _emptyKey = await _storage.GetForAsync(string.Empty, string.Empty);
        _otherNamespace = await _storage.GetForAsync(string.Empty, "other");
    }

    [Fact] void should_use_one_storage_for_the_null_and_empty_keys() => ReferenceEquals(_nullKey, _emptyKey).ShouldBeTrue();

    [Fact] void should_keep_the_other_namespace_separate() => ReferenceEquals(_emptyKey, _otherNamespace).ShouldBeFalse();
}
