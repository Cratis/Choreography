// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_cleaning_up_jobs_with_removed_types : given.the_manager
{
    readonly ManualClock _clock = new();
    readonly JobType _absent = new("AbsentJob");
    readonly JobType _advertised = new("AdvertisedJob");
    readonly JobType _unknown = new("UnknownCoverageJob");
    JobId _failed;
    JobId _raced;
    JobId _remote;
    JobId _uncertain;
    int _attemptsAtFirstSighting;

    protected override JobsOptions CreateOptions() => new()
    {
        CleanupCadence = Timeout.InfiniteTimeSpan,
        UnresolvableJobTimeout = TimeSpan.FromHours(1),
        MaxTerminalJobsPerCleanup = 2
    };

    protected override TimeProvider CreateTimeProvider() => _clock;

    void Establish()
    {
        _failed = Add(_absent);
        _raced = Add(_absent);
        _remote = Add(_advertised);
        _uncertain = Add(_unknown);
        _jobTypeCoverage.IsAdvertised(Arg.Any<JobType>()).Returns(false);
        _jobStorage.TryFailJob(Arg.Any<JobId>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>()).Returns(Catch.Success(false));
        _jobStorage.TryFailJob(_failed, Arg.Any<JobStatus[]>(), 0, Arg.Is<JobStatusChanged>(change =>
            change.Status == JobStatus.Failed && change.Occurred == _clock.GetUtcNow())).Returns(_ =>
            {
                _storedJobs.RemoveAll(job => job.Id == _failed);
                return Catch.Success(true);
            });
    }

    async Task Because()
    {
        await _manager.Rehydrate();
        await WaitForRehydration();
        _attemptsAtFirstSighting = _jobStorage.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IJobStorage.TryFailJob));

        _jobTypeCoverage.IsAdvertised(_advertised).Returns(true);
        _jobTypeCoverage.IsAdvertised(_unknown).Returns((bool?)null);
        _clock.Advance(_options.Value.UnresolvableJobTimeout);
        await _manager.CleanupDeadJobs();
        await _manager.CleanupDeadJobs();
    }

    [Fact] void should_only_start_the_clock_at_first_sighting() => _attemptsAtFirstSighting.ShouldEqual(0);

    [Fact]
    async Task should_fail_the_unadvertised_job_once() => await _jobStorage.Received(1).TryFailJob(
        _failed, Arg.Is<JobStatus[]>(statuses => statuses.Contains(JobStatus.Running) && !statuses.Contains(JobStatus.Stopped)), 0, Arg.Any<JobStatusChanged>());

    [Fact]
    async Task should_keep_the_job_whose_update_did_not_match() => await _jobStorage.Received(2).TryFailJob(
        _raced, Arg.Any<JobStatus[]>(), 0, Arg.Any<JobStatusChanged>());

    [Fact]
    async Task should_not_fail_jobs_advertised_or_missing_coverage() => await _jobStorage.DidNotReceive().TryFailJob(
        Arg.Is<JobId>(id => id == _remote || id == _uncertain), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>());

    JobId Add(JobType type)
    {
        var id = JobId.New();
        _storedJobs.Add(new JobState { Id = id, Type = type, Status = JobStatus.Running, Created = _clock.GetUtcNow().AddSeconds(_storedJobs.Count) });
        return id;
    }

    sealed class ManualClock : TimeProvider
    {
        long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(_ticks);
        public void Advance(TimeSpan elapsed) => _ticks += elapsed.Ticks;
    }
}
