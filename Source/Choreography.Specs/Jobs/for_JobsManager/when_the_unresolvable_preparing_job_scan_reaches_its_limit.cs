// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_the_unresolvable_preparing_job_scan_reaches_its_limit : given.the_manager
{
    readonly ILogger<JobsManager> _logger = Substitute.For<ILogger<JobsManager>>();

    protected override JobsOptions CreateOptions() => new() { MaxTerminalJobsPerCleanup = 1 };

    protected override ILogger<JobsManager> CreateLogger() => _logger;

    void Establish()
    {
        _logger.IsEnabled(LogLevel.Warning).Returns(true);
        var now = DateTimeOffset.UtcNow;
        _storedJobs.AddRange(Enumerable.Range(0, 51).Select(index => new JobState
        {
            Id = JobId.New(),
            Type = new JobType("RemovedJob"),
            Status = JobStatus.PreparingJob,
            Created = now.AddSeconds(-index)
        }));
    }

    Task Because() => _silo.TimerRegistry.FireAllAsync();

    [Fact]
    async Task should_bound_the_failure_scan_even_when_more_jobs_remain() => await _jobStorage.Received(50).GetJobSummaries(
        Arg.Is<JobQuery>(query => query.Statuses.Contains(JobStatus.PreparingJob)));

    [Fact]
    void should_warn_that_the_failure_scan_reached_the_limit() => _logger.ReceivedCalls().Any(call =>
        call.GetMethodInfo().Name == nameof(ILogger.Log) &&
        call.GetArguments()[1] is EventId eventId && string.Equals(eventId.Name, nameof(JobsManagerLogMessages.UnresolvableJobFailureScanLimitReached), StringComparison.Ordinal)).ShouldBeTrue();
}
