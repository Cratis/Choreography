// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_cleaning_up_terminal_jobs;

public class with_recently_window_failed_jobs : given.the_manager
{
    readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
    JobId _freshFailure;

    protected override JobsOptions CreateOptions() => new() { TerminalJobRetention = TimeSpan.FromHours(1), MaxTerminalJobsPerCleanup = 1 };

    void Establish()
    {
        _freshFailure = AddFailure(_now, _now.AddDays(-3));
        AddFailure(_now.AddHours(-2), _now.AddDays(-2));
        var pagesRead = 0;
        _jobStorage.When(storage => storage.GetJobs(Arg.Is<JobQuery>(query => query.Statuses.Contains(JobStatus.Failed))))
            .Do(_ =>
            {
                if (++pagesRead > 3)
                {
                    throw new InvalidOperationException("Retention did not advance past the retained job");
                }
            });
        _jobStorage.RemoveTerminal(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<int>())
            .Returns(call => Catch.Success(_storedJobs.RemoveAll(job => job.Id == call.Arg<JobId>()) > 0));
        _jobStorage.RemoveTerminal(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>())
            .Returns(call => Catch.Success(_storedJobs.RemoveAll(job => job.Id == call.Arg<JobId>()) > 0));
    }

    Task Because() => _manager.CleanupDeadJobs();

    [Fact]
    void should_remove_only_the_failure_whose_retention_period_has_elapsed() =>
        _storedJobs.Select(job => job.Id).ShouldEqual([_freshFailure]);

    JobId AddFailure(DateTimeOffset occurred, DateTimeOffset created)
    {
        var type = new JobType("ReinstalledJob");
        var job = new JobState
        {
            Id = JobId.New(),
            Type = type,
            ExecutionId = Guid.NewGuid(),
            Status = JobStatus.Failed,
            Created = created,
            StatusChanges =
            [
                new() { Status = JobStatus.StartingSteps, Occurred = created },
                new() { Status = JobStatus.Running, Occurred = _now.AddDays(-1) },
                new() { Status = JobStatus.Failed, Occurred = occurred, ExceptionMessages = [$"Job type '{type}' is not registered on any host"] }
            ]
        };
        _storedJobs.Add(job);
        return job.Id;
    }
}
