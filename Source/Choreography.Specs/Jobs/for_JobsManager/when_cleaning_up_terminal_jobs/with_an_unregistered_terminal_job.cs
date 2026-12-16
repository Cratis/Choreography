// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Storage.Jobs;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_cleaning_up_terminal_jobs;

public class with_an_unregistered_terminal_job : given.the_manager
{
    protected override JobsOptions CreateOptions() => new() { MaxTerminalJobsPerCleanup = 1, TerminalJobRetention = TimeSpan.FromDays(1) };

    void Establish()
    {
        var type = new JobType("RemovedJob");
        var created = DateTimeOffset.UtcNow.AddDays(-4);
        _storedJobs.Add(new()
        {
            Id = JobId.New(),
            Type = type,
            Created = created,
            Status = JobStatus.Failed,
            ExecutionId = Guid.NewGuid(),
            StatusChanges =
            [
                new() { Status = JobStatus.Running, Occurred = created.AddHours(1) },
                new() { Status = JobStatus.Failed, Occurred = created.AddHours(2), ExceptionMessages = [$"Job type '{type}' is not registered on any host"] }
            ]
        });
        _storedJobs.Add(new() { Id = JobId.New(), Created = created.AddDays(1), Status = JobStatus.CompletedSuccessfully });
        _jobStorage.GetJobs(Arg.Is<JobQuery>(query => query.Statuses.Contains(JobStatus.Failed)))
            .Returns(Catch.Success<IImmutableList<JobState>>([]));
        _jobStorage.RemoveTerminal(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<int>())
            .Returns(call => Catch.Success(_storedJobs.RemoveAll(job => job.Id == call.Arg<JobId>()) > 0));
    }

    Task Because() => _manager.CleanupDeadJobs();

    [Fact]
    void should_expire_an_unknown_job_and_reach_the_next_terminal_job() => _storedJobs.ShouldBeEmpty();
}
