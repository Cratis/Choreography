// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.Logging;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_the_storage_cannot_fence_terminal_removal : given.the_manager
{
    readonly ILogger<JobsManager> _logger = Substitute.For<ILogger<JobsManager>>();

    protected override JobsOptions CreateOptions() => new() { UnresolvableJobWindow = TimeSpan.FromMinutes(30), UnresolvableJobTimeout = TimeSpan.Zero };

    protected override ILogger<JobsManager> CreateLogger() => _logger;

    void Establish()
    {
        _logger.IsEnabled(LogLevel.Warning).Returns(true);
        var type = new JobType("UnresolvableJob");
        var created = DateTimeOffset.UtcNow.AddHours(-2);
        _jobTypeCoverage.IsAdvertised(type).Returns(false);
        _jobStorage.TryFailJob(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>()).Returns(Catch.Success(true));
        _storedJobs.Add(new()
        {
            Id = JobId.New(),
            Type = type,
            Created = created,
            ExecutionId = Guid.NewGuid(),
            Status = JobStatus.Running,
            StatusChanges =
            [
                new() { Status = JobStatus.StartingSteps, Occurred = created.AddMinutes(1) },
                new() { Status = JobStatus.Running, Occurred = created.AddMinutes(2) }
            ]
        });
    }

    async Task Because()
    {
        await _silo.TimerRegistry.FireAllAsync();
        await _silo.TimerRegistry.FireAllAsync();
    }

    [Fact]
    async Task should_leave_the_checkpoint_running() => await _jobStorage.DidNotReceive().TryFailJob(
        Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>());

    [Fact]
    void should_warn_once_about_the_unsupported_window() => _logger.Received(1).Log(
        LogLevel.Warning, Arg.Any<EventId>(), Arg.Any<Arg.AnyType>(), Arg.Any<Exception?>(), Arg.Any<Func<Arg.AnyType, Exception?, string>>());
}
