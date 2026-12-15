// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Storage.Jobs.for_IJobStepStorage.when_removing_steps_for_an_execution;

public class with_a_legacy_provider : Specification
{
    readonly JobId _id = JobId.New();
    IJobStepStorage _original;
    IJobStepStorage _legacy;
    Catch _result;

    void Establish()
    {
        _original = Substitute.For<IJobStepStorage>();
        _original.RemoveAllForJob(_id).Returns(Task.FromResult(Catch.Success()));
        _legacy = new given.legacy_step_storage(_original);
    }

    async Task Because() => _result = await _legacy.RemoveAllForJob(_id, Guid.NewGuid());

    [Fact] void should_finish_without_error() => _result.IsSuccess.ShouldBeTrue();
    [Fact] void should_not_delete_steps_without_checking_their_execution() => _original.DidNotReceive().RemoveAllForJob(_id);
}
