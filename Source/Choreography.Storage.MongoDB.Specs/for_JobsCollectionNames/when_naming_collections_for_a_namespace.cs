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

    [Fact]
    void should_treat_a_null_and_an_empty_scope_as_the_same_key() =>
        (JobsCollectionNames.For(null, "bc") == JobsCollectionNames.For(string.Empty, "bc")).ShouldBeTrue();

    [Fact]
    void should_treat_a_null_and_an_empty_namespace_as_the_same_key() =>
        (JobsCollectionNames.For("a", null) == JobsCollectionNames.For("a", string.Empty)).ShouldBeTrue();
}
