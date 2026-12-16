// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_unresolvable_job_cleanup_is_disabled : given.the_manager
{
    protected override JobsOptions CreateOptions() => new() { UnresolvableJobTimeout = Timeout.InfiniteTimeSpan };

    void Establish()
    {
        _jobTypeCoverage.IsAdvertised(Arg.Any<JobType>()).Returns(false);
        _storedJobs.Add(new JobState
        {
            Id = JobId.New(),
            Type = new JobType("RemovedJob"),
            Status = JobStatus.PreparingJob,
            HasStoredStepPlan = true
        });
    }

    Task Because() => _silo.TimerRegistry.FireAllAsync();

    [Fact]
    async Task should_not_consider_failing_the_job() => await _jobStorage.DidNotReceive().GetJobSummaries(Arg.Is<JobQuery>(query => query.Statuses.Contains(JobStatus.PreparingJob)));
}
