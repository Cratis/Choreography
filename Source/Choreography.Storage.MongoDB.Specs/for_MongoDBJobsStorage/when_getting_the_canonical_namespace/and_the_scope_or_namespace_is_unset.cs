// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_MongoDBJobsStorage.when_getting_the_canonical_namespace;

public class and_the_scope_or_namespace_is_unset : given.a_jobs_storage
{
    readonly (string Scope, string Namespace)[] _keys = [("scope", null!), ("scope", ""), (null!, "hive"), ("", "hive")];
    IEnumerable<string> _spellings;

    protected override IReadOnlyList<string> ExistingDatabases => ["A-Hive"];

    protected override Func<string, string, string> Resolver => (_, name) => $"A-{name}";

    void Because() => _spellings = _keys.Select(key => _storage.GetCanonicalNamespace(key.Scope, key.Namespace)).ToArray();

    [Fact] void should_preserve_the_namespace() => _spellings.ShouldEqual(_keys.Select(key => key.Namespace));
}
