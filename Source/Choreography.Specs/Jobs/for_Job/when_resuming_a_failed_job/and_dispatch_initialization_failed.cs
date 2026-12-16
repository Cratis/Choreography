// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class and_dispatch_initialization_failed : given.a_job_with_a_durable_plan
{
    async Task Establish()
    {
        _job.BeforeDispatching = _ => Task.FromException(new InvalidOperationException("Dispatch initialization failed"));
        (await _job.Start(new())).IsSuccess.ShouldBeFalse();
        _job.BeforeDispatching = null;
    }

    async Task Because() => _result = await _job.ResumeFailed();

    [Fact] void should_refuse_to_resume() => _result.AsT1.AsT0.ShouldEqual(CannotResumeJobError.JobCannotBeResumed);
    [Fact] void should_leave_the_job_failed() => _job.CurrentState.Status.ShouldEqual(JobStatus.Failed);
}
