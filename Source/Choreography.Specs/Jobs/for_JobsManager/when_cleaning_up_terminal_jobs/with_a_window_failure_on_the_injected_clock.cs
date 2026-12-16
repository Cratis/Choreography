// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_cleaning_up_terminal_jobs;

[PerFactSpecificationLifecycle]
public class with_a_window_failure_on_the_injected_clock : given.the_manager
{
    readonly AdjustableClock _clock = new();
    JobState _job;

    protected override bool HasWindowStorage => true;

    protected override JobsOptions CreateOptions() => new()
    {
        TerminalJobRetention = TimeSpan.FromHours(1),
        UnresolvableJobWindow = TimeSpan.FromMinutes(30),
        UnresolvableJobTimeout = TimeSpan.Zero
    };

    protected override TimeProvider CreateTimeProvider() => _clock;

    void Establish()
    {
        var created = DateTimeOffset.UtcNow.AddDays(-2);
        _job = new()
        {
            Id = JobId.New(),
            Type = new("UnavailableJob"),
            Created = created,
            Status = JobStatus.Running,
            ExecutionId = Guid.NewGuid(),
            StatusChanges =
            [
                new() { Status = JobStatus.StartingSteps, Occurred = created.AddMinutes(1) },
                new() { Status = JobStatus.Running, Occurred = created.AddMinutes(2) }
            ]
        };
        _storedJobs.Add(_job);
        _jobTypeCoverage.IsAdvertised(_job.Type).Returns(false);
        _windowStorage.TryFail(_job.Id, _job.ExecutionId, Arg.Any<JobStatus[]>(), 2, Arg.Any<JobStatusChanged>()).Returns(call =>
        {
            _job.Status = JobStatus.Failed;
            _job.StatusChanges.Add(call.Arg<JobStatusChanged>());
            return Catch.Success(true);
        });
        _windowStorage.TryRemoveTerminal(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<int>())
            .Returns(call => Catch.Success(_storedJobs.RemoveAll(job => job.Id == call.Arg<JobId>()) > 0));
    }

    [Fact]
    async Task should_retain_the_job_for_a_full_hour_after_failure_on_the_same_clock()
    {
        await _silo.TimerRegistry.FireAllAsync();
        _job.Status.ShouldEqual(JobStatus.Failed);
        _job.StatusChanges[^1].Occurred.ShouldEqual(_clock.Now);
        _clock.Now = _clock.Now.AddMinutes(59);
        await _silo.TimerRegistry.FireAllAsync();
        _storedJobs.ShouldContain(_job);
        _clock.Now = _clock.Now.AddMinutes(2);
        await _silo.TimerRegistry.FireAllAsync();
        _storedJobs.ShouldBeEmpty();
    }

    sealed class AdjustableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
