// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_cleaning_up_jobs_with_removed_types : given.the_manager
{
    readonly FixedClock _clock = new();
    readonly Guid _executionId = Guid.NewGuid();
    JobId _failed;
    JobId _raced;
    JobId[] _vetoed;
    int _summaryReadsDuringRehydration;
    bool _failedOnFirstTick;

    protected override JobsOptions CreateOptions() => new() { UnresolvableJobTimeout = TimeSpan.FromHours(1), MaxTerminalJobsPerCleanup = 1 };

    protected override TimeProvider CreateTimeProvider() => _clock;

    void Establish()
    {
        _raced = Add("RacedJob", false, false);
        _vetoed =
        [
            Add("YoungJob", false, false, recentChange: true),
            Add("AdvertisedJob", true, true),
            Add("UnknownCoverageJob", null, null),
            Add("JoiningHostJob", false, true),
            Add("LostCoverageJob", false, null)
        ];
        _failed = Add("OldJob", false, false);
        _jobStepStorage.CountForJob(Arg.Any<JobId>(), Arg.Any<JobStepStatus[]>()).Returns(Catch.Success(0));
        _jobStorage.TryFailJob(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>()).Returns(Catch.Success(false));
        _jobStorage.TryFailJob(_failed, _executionId, Arg.Any<JobStatus[]>(), 0, Arg.Is<JobStatusChanged>(change =>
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
        _summaryReadsDuringRehydration = _jobStorage.ReceivedCalls().Count(call =>
            call.GetMethodInfo().Name == nameof(IJobStorage.GetJobSummaries) &&
            call.GetArguments()[0] is JobQuery query && query.Statuses.Contains(JobStatus.PreparingJob));
        await _silo.TimerRegistry.FireAllAsync();
        _failedOnFirstTick = _storedJobs.TrueForAll(job => job.Id != _failed);
        await _silo.TimerRegistry.FireAllAsync();
    }

    [Fact] void should_not_scan_for_removed_types_during_rehydration() => _summaryReadsDuringRehydration.ShouldEqual(0);

    [Fact]
    async Task should_page_through_preparing_jobs_and_fail_the_old_unadvertised_job_once()
    {
        _failedOnFirstTick.ShouldBeTrue();
        await _jobStorage.Received(1).TryFailJob(
            _failed, _executionId, Arg.Is<JobStatus[]>(statuses => statuses.Length == 1 && statuses[0] == JobStatus.PreparingJob), 0, Arg.Any<JobStatusChanged>());
    }

    [Fact]
    async Task should_find_and_retry_the_job_whose_fenced_update_did_not_match() => await _jobStorage.Received(2).TryFailJob(
        _raced, _executionId, Arg.Any<JobStatus[]>(), 0, Arg.Any<JobStatusChanged>());

    [Fact]
    async Task should_not_fail_jobs_that_are_young_advertised_or_missing_coverage() => await _jobStorage.DidNotReceive().TryFailJob(
        Arg.Is<JobId>(id => _vetoed.Contains(id)), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>());

    JobId Add(string name, bool? firstCoverage, bool? secondCoverage, bool recentChange = false)
    {
        var id = JobId.New();
        var type = new JobType(name);
        var now = _clock.GetUtcNow();
        _jobTypeCoverage.IsAdvertised(type).Returns(firstCoverage, secondCoverage);
        _storedJobs.Add(new JobState
        {
            Id = id,
            Type = type,
            Status = JobStatus.PreparingJob,
            ExecutionId = _executionId,
            Created = now.AddHours(-2).AddSeconds(_storedJobs.Count),
            StatusChanges = recentChange ? [new() { Status = JobStatus.PreparingJob, Occurred = now.AddMinutes(-1) }] : []
        });
        return id;
    }

    sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddDays(1);
    }
}
