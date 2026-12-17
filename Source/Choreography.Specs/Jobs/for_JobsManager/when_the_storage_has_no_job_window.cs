// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager;

public class when_the_storage_has_no_job_window : given.the_manager
{
    readonly JobId _runningJob = JobId.New();

    protected override JobsOptions CreateOptions() => new()
    {
        UnresolvableJobWindow = TimeSpan.FromMinutes(30),
        UnresolvableJobTimeout = TimeSpan.Zero,
        TerminalJobRetention = TimeSpan.FromHours(1)
    };

    void Establish()
    {
        var type = new JobType("UnresolvableJob");
        var created = DateTimeOffset.UtcNow.AddHours(-2);
        _jobTypeCoverage.IsAdvertised(type).Returns(false);
        _storedJobs.Add(new()
        {
            Id = _runningJob,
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
        _storedJobs.Add(new() { Id = JobId.New(), Created = created, Status = JobStatus.CompletedSuccessfully });
        _jobStorage.RemoveTerminal(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<int>())
            .Returns(call => Catch.Success(_storedJobs.RemoveAll(job => job.Id == call.Arg<JobId>()) > 0));
        _jobStorage.TryFailJob(_runningJob, Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>())
            .Returns(_ =>
            {
                _storedJobs.Single().Status = JobStatus.Failed;
                return Catch.Success(true);
            });
    }

    Task Because() => _silo.TimerRegistry.FireAllAsync();

    [Fact]
    void should_retain_the_running_checkpoint_and_remove_the_expired_ordinary_job()
    {
        var job = _storedJobs.Single();
        (job.Id, job.Status).ShouldEqual((_runningJob, JobStatus.Running));
    }
}
