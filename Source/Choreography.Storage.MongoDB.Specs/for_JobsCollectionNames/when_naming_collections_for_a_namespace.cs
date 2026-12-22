// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_JobsCollectionNames;

public class when_naming_collections_for_a_namespace : Specification
{
    JobsCollectionNames _names;

    void Because() => _names = JobsCollectionNames.For("a", "bc");

    [Fact] void should_keep_the_persisted_job_collection_name() => _names.Jobs.ShouldEqual("jobs-b534ce16ac9c8b36823f39a395ce8e0e");

    [Fact]
    void should_distinguish_the_boundary_between_scope_and_namespace() =>
        (JobsCollectionNames.For("a", "bc") == JobsCollectionNames.For("ab", "c")).ShouldBeFalse();

    [Theory]
    [InlineData(null, "bc")]
    [InlineData("a", null)]
    void should_treat_null_and_empty_parts_as_the_same_key(string? scope, string? @namespace) =>
        (JobsCollectionNames.For(scope, @namespace) == JobsCollectionNames.For(scope ?? string.Empty, @namespace ?? string.Empty)).ShouldBeTrue();
}
