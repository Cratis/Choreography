// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_an_unregistered_job_type_stays_unresolvable : given.the_manager
{
    JobState _job;
    JobState _saved;

    protected override JobsOptions CreateOptions() => new() { UnresolvableJobTimeout = TimeSpan.FromMilliseconds(50) };

    void Establish()
    {
        _job = new JobState { Id = JobId.New(), Type = new JobType("RemovedJob"), Status = JobStatus.Running, Created = DateTimeOffset.UtcNow };
        _storedJobs.Add(_job);
        _jobStorage.Save(_job.Id, Arg.Any<JobState>()).Returns(callInfo =>
        {
            _saved = callInfo.Arg<JobState>();
            return Task.FromResult(Cratis.Monads.Catch.Success<OneOf.Types.None, Storage.Jobs.JobError>(default));
        });
    }

    async Task Because()
    {
        await _manager.Rehydrate();
        await WaitForRehydration();
        _firstSightingSaved = _saved is not null;
        await Task.Delay(100);
        await _manager.CleanupDeadJobs();
    }

    bool _firstSightingSaved;

    [Fact] void should_not_fail_the_job_on_first_sighting() => _firstSightingSaved.ShouldBeFalse();
    [Fact] void should_fail_the_job_after_the_timeout() => _saved.Status.ShouldEqual(JobStatus.Failed);
    [Fact] void should_record_why() => _saved.StatusChanges[^1].ExceptionMessages.ShouldNotBeEmpty();
}
