// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_a_staged_job_cannot_read_its_steps : when_running_in_stages.given.a_job_with_three_stages
{
    async Task Establish()
    {
        await _job.Start(new());
        CountStepsInStorage();
        _jobStepStorage.GetForJob(_jobId, Arg.Any<JobStepStatus[]>())
            .Returns(Task.FromResult<Catch<IImmutableList<JobStepState>>>(new InvalidOperationException("storage is down")));
    }

    Task Because() => _job.RunWatchdog();

    [Fact] void should_leave_the_job_running() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
    [Fact] void should_not_finalize_it() => _job.AllStepsCompletedCount.ShouldEqual(0);
}
