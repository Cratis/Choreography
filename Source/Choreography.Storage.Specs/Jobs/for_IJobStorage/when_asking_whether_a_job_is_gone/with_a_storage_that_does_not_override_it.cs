// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Storage.Jobs.for_IJobStorage.when_asking_whether_a_job_is_gone;

public class with_a_storage_that_does_not_override_it : given.a_legacy_store
{
    Catch<bool> _result;
    void Establish() => _original.GetJob(_id).Returns(Task.FromResult<Catch<JobState, JobError>>(JobError.NotFound));
    async Task Because() => _result = await _legacy.IsGone(_id);

    [Fact] void should_not_say_that_it_is_gone() => _result.Match(isGone => isGone, _ => true).ShouldBeFalse();
}
