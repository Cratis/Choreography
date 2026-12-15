// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_an_unresolvable_job_timeout_is_disabled : given.the_manager
{
    JobState _job;

    protected override JobsOptions CreateOptions() => new() { UnresolvableJobTimeout = TimeSpan.Zero };

    void Establish()
    {
        _job = new JobState { Id = JobId.New(), Type = new JobType("RemovedJob"), Status = JobStatus.Running, Created = DateTimeOffset.UtcNow };
        _storedJobs.Add(_job);
    }

    async Task Because()
    {
        await _manager.Rehydrate();
        await WaitForRehydration();
        await _manager.CleanupDeadJobs();
    }

    [Fact] void should_leave_the_job_alone() => _ = _jobStorage.DidNotReceive().Save(_job.Id, Arg.Any<JobState>());
}
