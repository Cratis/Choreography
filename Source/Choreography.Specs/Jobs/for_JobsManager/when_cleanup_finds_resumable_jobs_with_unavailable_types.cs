// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_cleanup_finds_resumable_jobs_with_unavailable_types : given.the_manager
{
    readonly ILogger<JobsManager> _logger = Substitute.For<ILogger<JobsManager>>();
    readonly JobType _jobType = new("RemovedJob");
    readonly List<KeyValuePair<string, object?>[]> _warnings = [];
    (JobId Id, JobStatus Status)[] _jobs;

    protected override JobsOptions CreateOptions() => new() { MaxTerminalJobsPerCleanup = 1 };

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
        _jobs =
        [
            (JobId.New(), JobStatus.PreparingSteps),
            (JobId.New(), JobStatus.Running),
            (JobId.New(), JobStatus.StartingSteps),
            (JobId.New(), JobStatus.PreparingSteps),
            (JobId.New(), JobStatus.Running)
        ];
        _storedJobs.AddRange(_jobs.Select((job, index) => new JobState
        {
            Id = job.Id,
            Type = _jobType,
            Status = job.Status,
            HasStoredStepPlan = job.Status == JobStatus.PreparingSteps,
            Created = DateTimeOffset.UnixEpoch.AddSeconds(index)
        }));
    }

    Task Because() => _silo.TimerRegistry.FireAllAsync();

    [Fact]
    async Task should_never_fail_a_job_that_may_have_persisted_steps() => await _jobStorage.DidNotReceive().TryFailJob(
        Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>());

    [Fact]
    void should_warn_once_per_waiting_job_in_the_first_pages_only()
    {
        foreach (var job in _jobs.Take(4))
        {
            _warnings.Count(state => state.Contains(new("JobId", job.Id)) && state.Contains(new("JobType", _jobType)) && state.Contains(new("Status", job.Status)))
                .ShouldEqual(1);
        }
        _warnings.Count.ShouldEqual(4);
    }
}
