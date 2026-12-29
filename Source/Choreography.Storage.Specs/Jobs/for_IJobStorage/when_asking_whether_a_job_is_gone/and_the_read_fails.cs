// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Storage.Jobs.for_IJobStorage.when_asking_whether_a_job_is_gone;

public class and_the_read_fails : given.a_legacy_store
{
    Catch<bool> _result;
    readonly Exception _error = new("no answer");
    void Establish() => _original.GetJob(_id).Returns(Task.FromResult<Catch<JobState, JobError>>(_error));
    async Task Because() => _result = await _legacy.IsGone(_id);

    [Fact] void should_preserve_the_exception() => _result.Match(_ => null!, error => error).ShouldBeSame(_error);
}
