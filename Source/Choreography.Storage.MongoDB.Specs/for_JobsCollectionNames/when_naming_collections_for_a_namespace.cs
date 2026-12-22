// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_JobsCollectionNames;

public class when_naming_collections_for_a_namespace : Specification
{
    JobsCollectionNames _names;

    void Because() => _names = JobsCollectionNames.For("a", "bc");

    [Fact] void should_keep_the_persisted_job_collection_name() => _names.Jobs.ShouldEqual("jobs-b534ce16ac9c8b36823f39a395ce8e0e");

    [Theory]
    [InlineData("a", "bc", "ab", "c")]
    [InlineData(null, "bc", "", "bc")]
    [InlineData("a", null, "a", "")]
    void should_distinguish_pairs(string? leftScope, string? leftNamespace, string? rightScope, string? rightNamespace) =>
        (JobsCollectionNames.For(leftScope, leftNamespace) == JobsCollectionNames.For(rightScope, rightNamespace)).ShouldBeFalse();
}
