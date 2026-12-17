// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_the_unresolvable_job_window_is_enabled : given.the_manager
{
    static readonly TimeSpan _window = TimeSpan.FromMinutes(30);
    readonly FixedClock _clock = new();
    JobState[] _eligible;
    JobId[] _stillStarting;
    JobId[] _vetoed;
    JobId[] _coverageChanged;
    JobId[] _legacy;

    protected override bool HasWindowStorage => true;

    protected override JobsOptions CreateOptions() => new() { UnresolvableJobWindow = _window };

    protected override TimeProvider CreateTimeProvider() => _clock;

    void Establish()
    {
        var boundary = _clock.GetUtcNow() - _window;
        _eligible = [Add("RunningJobAtTheWindow", JobStatus.Running, (false, false), boundary)];
        var unstamped = Add("UnstampedJob", JobStatus.Running, (false, false), boundary);
        unstamped.ExecutionId = null;
        var noCheckpoint = Add("NoCheckpointJob", JobStatus.Running, (false, false), boundary);
        noCheckpoint.StatusChanges.RemoveAt(0);
        var incompleteDispatch = Add("IncompleteDispatchJob", JobStatus.Running, (false, false), boundary);
        incompleteDispatch.StatusChanges.RemoveAt(1);
        _legacy = [unstamped.Id, noCheckpoint.Id, incompleteDispatch.Id];
        _stillStarting =
        [
            Add("OldStartingJob", JobStatus.StartingSteps, (false, false), boundary).Id,
            Add("OldPreparingStepsJob", JobStatus.PreparingSteps, (false, false), boundary).Id
        ];
        var resolvable = Add("ResolvableJob", JobStatus.Running, (false, false));
        _jobTypes.GetClrTypeFor(resolvable.Type).Returns(Result.Success<Type, IJobTypes.GetClrTypeForError>(typeof(NullJobWithSomeRequest)));
        _vetoed =
        [
            Add("YoungJob", JobStatus.Running, (false, false), boundary.AddTicks(1)).Id,
            Add("AdvertisedJob", JobStatus.Running, (true, true)).Id,
            Add("UnknownCoverageJob", JobStatus.Running, (null, null)).Id,
            resolvable.Id
        ];
        _coverageChanged =
        [
            Add("JoiningHostJob", JobStatus.Running, (false, true)).Id,
            Add("LostCoverageJob", JobStatus.Running, (false, null)).Id
        ];
        _windowStorage.TryRemoveTerminal(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<int>()).Returns(Catch.Success(false));
        _windowStorage.TryFail(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>()).Returns(Catch.Success(true));
    }

    Task Because() => _silo.TimerRegistry.FireAllAsync();

    [Fact]
    async Task should_conditionally_fail_old_running_jobs_that_no_host_advertises()
    {
        foreach (var job in _eligible)
        {
            await _windowStorage.Received(1).TryFail(
                job.Id,
                job.ExecutionId,
                Arg.Is<JobStatus[]>(statuses => statuses.Length == 1 && statuses[0] == JobStatus.Running),
                job.StatusChanges.Count,
                Arg.Is<JobStatusChanged>(change => change.Status == JobStatus.Failed && change.Occurred == _clock.GetUtcNow() &&
                    change.ReasonCode == JobFailureReason.UnresolvableJobWindow));
        }
    }

    [Fact]
    async Task should_not_fail_old_jobs_that_are_still_starting() => await _windowStorage.DidNotReceive().TryFail(
        Arg.Is<JobId>(id => _stillStarting.Contains(id)), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>());

    [Fact]
    async Task should_not_fail_young_resolvable_advertised_or_unconfirmed_jobs() => await _windowStorage.DidNotReceive().TryFail(
        Arg.Is<JobId>(id => _vetoed.Contains(id)), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>());

    [Fact]
    async Task should_not_fail_jobs_if_coverage_changes_before_the_conditional_write() => await _windowStorage.DidNotReceive().TryFail(
        Arg.Is<JobId>(id => _coverageChanged.Contains(id)), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>());

    [Fact]
    async Task should_not_fail_jobs_without_a_recoverable_checkpoint() => await _windowStorage.DidNotReceive().TryFail(
        Arg.Is<JobId>(id => _legacy.Contains(id)), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>());

    JobState Add(string name, JobStatus status, (bool? Initial, bool? Recheck) coverage, DateTimeOffset? lastStatusChange = null)
    {
        var type = new JobType(name);
        _jobTypeCoverage.IsAdvertised(type).Returns(coverage.Initial, coverage.Recheck);
        var occurred = lastStatusChange ?? _clock.GetUtcNow().AddHours(-1);
        var job = new JobState
        {
            Id = JobId.New(),
            Type = type,
            Status = status,
            ExecutionId = Guid.NewGuid(),
            Created = _clock.GetUtcNow().AddHours(-2),
            HasStoredStepPlan = status == JobStatus.PreparingSteps,
            StatusChanges = status is JobStatus.Running
                ? [new() { Status = JobStatus.StartingSteps, Occurred = occurred.AddMinutes(-1) }, new() { Status = status, Occurred = occurred }]
                : [new() { Status = status, Occurred = occurred }]
        };
        _storedJobs.Add(job);
        return job;
    }

    sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddDays(1);
    }
}
