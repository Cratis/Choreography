// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class and_preparation_never_completed : given.the_job
{
    Result<ResumeJobSuccess, ResumeJobError> _result;

    void Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.ExecutionId = Guid.NewGuid();
    }

    async Task Because() => _result = await _job.ResumeFailed();

    [Fact] void should_refuse_to_resume() => _result.AsT1.AsT0.ShouldEqual(CannotResumeJobError.JobIsNotPrepared);
}
