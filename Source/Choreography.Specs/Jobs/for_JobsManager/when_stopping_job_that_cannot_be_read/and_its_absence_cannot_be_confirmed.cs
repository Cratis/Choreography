// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_stopping_job_that_cannot_be_read;

public class and_its_absence_cannot_be_confirmed : given.the_manager
{
    JobId _jobId;
    Result<StopJobError> _result;

    void Establish()
    {
        _jobId = JobId.New();
        _jobStorage.GetJob(_jobId).Returns(Task.FromResult<Catch<JobState, Storage.Jobs.JobError>>(Storage.Jobs.JobError.NotFound));
        _jobStorage.IsGone(_jobId).Returns(Task.FromResult<Catch<bool>>(new IOException("No current primary")));
    }

    async Task Because() => _result = await _manager.Stop(_jobId);

    [Fact] void should_not_say_that_the_job_is_missing() => (_result.TryGetError(out var refusal) ? refusal : StopJobError.JobNotFound).ShouldEqual(StopJobError.Unknown);
}
