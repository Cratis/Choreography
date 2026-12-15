// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_a_knowing_host_resumes_an_unresolvable_job_after_first_sighting : given.the_manager
{
    JobState _job;

    protected override JobsOptions CreateOptions() => new() { UnresolvableJobTimeout = TimeSpan.FromMilliseconds(50) };

    void Establish()
    {
        _job = new JobState { Id = JobId.New(), Type = new JobType("RemovedJob"), Status = JobStatus.Running, Created = DateTimeOffset.UtcNow };
        _storedJobs.Add(_job);
    }

    async Task Because()
    {
        await _manager.Rehydrate();
        await WaitForRehydration();
        await Task.Delay(100);
        _job.StatusChanges.Add(new JobStatusChanged { Status = JobStatus.Running, Occurred = DateTimeOffset.UtcNow });
        await _manager.CleanupDeadJobs();
    }

    [Fact] void should_not_fail_the_job() => _ = _jobStorage.DidNotReceive().Save(_job.Id, Arg.Any<JobState>());
}
