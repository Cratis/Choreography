// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.Logging;
using Orleans.TestKit;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_cleanup_reminder_finds_jobs_that_may_have_started_steps : given.the_manager
{
    readonly ILogger<JobsManager> _logger = Substitute.For<ILogger<JobsManager>>();
    readonly JobType _jobType = new("RemovedJob");
    readonly List<KeyValuePair<string, object?>[]> _warnings = [];
    (JobId Id, JobStatus Status)[] _jobs;
    int _readsBeforeReminder;

    protected override bool ConfigureCleanupReminders => true;

    protected override ILogger<JobsManager> CreateLogger() => _logger;

    void Establish()
    {
        _logger.IsEnabled(LogLevel.Warning).Returns(true);
        _logger.When(logger => logger.Log(LogLevel.Warning, Arg.Any<EventId>(), Arg.Any<Arg.AnyType>(), Arg.Any<Exception?>(), Arg.Any<Func<Arg.AnyType, Exception?, string>>()))
            .Do(call =>
            {
                // The logging generator reuses and clears its state after Log returns.
                if (call[2] is IEnumerable<KeyValuePair<string, object?>> state)
                {
                    _warnings.Add(state.ToArray());
                }
            });
        _jobTypeCoverage.IsAdvertised(_jobType).Returns(false);
        _jobs = [(JobId.New(), JobStatus.Running), (JobId.New(), JobStatus.StartingSteps)];
        _storedJobs.AddRange(_jobs.Select(job => new JobState
        {
            Id = job.Id,
            Type = _jobType,
            Status = job.Status,
            Created = DateTimeOffset.UnixEpoch
        }));
    }

    async Task Because()
    {
        await _silo.TimerRegistry.FireAllAsync();
        _readsBeforeReminder = _jobStorage.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IJobStorage.GetJobSummaries));
        await _silo.FireAllReminders();
    }

    [Fact]
    async Task should_scan_on_the_reminder_instead_of_an_activation_timer()
    {
        _readsBeforeReminder.ShouldEqual(0);
        await _jobStorage.Received(1).GetJobSummaries(Arg.Any<JobQuery>());
    }

    [Fact]
    async Task should_never_fail_a_job_whose_steps_may_have_run() => await _jobStorage.DidNotReceive().TryFailJob(
        Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>());

    [Fact]
    void should_warn_once_per_waiting_job_with_its_id_type_and_status()
    {
        foreach (var job in _jobs)
        {
            _warnings.Count(state => state.Contains(new("JobId", job.Id)) && state.Contains(new("JobType", _jobType)) && state.Contains(new("Status", job.Status)))
                .ShouldEqual(1);
        }
    }
}
