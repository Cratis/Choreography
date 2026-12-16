// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_cleaning_up_terminal_jobs;

public class with_a_skewed_clock_and_the_unresolvable_window_off : given.the_manager
{
    readonly JobId _recentJob = JobId.New();

    protected override JobsOptions CreateOptions() => new()
    {
        TerminalJobRetention = TimeSpan.FromHours(1),
        UnresolvableJobWindow = TimeSpan.Zero
    };

    protected override TimeProvider CreateTimeProvider() => new FutureClock();

    void Establish()
    {
        var now = DateTimeOffset.UtcNow;
        _storedJobs.Add(new() { Id = JobId.New(), Created = now.AddHours(-2), Status = JobStatus.CompletedSuccessfully });
        _storedJobs.Add(new() { Id = _recentJob, Created = now, Status = JobStatus.CompletedSuccessfully });
        _jobStorage.RemoveTerminal(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<int>())
            .Returns(call => Catch.Success(_storedJobs.RemoveAll(job => job.Id == call.Arg<JobId>()) > 0));
    }

    Task Because() => _manager.CleanupDeadJobs();

    [Fact]
    void should_remove_only_jobs_expired_on_the_wall_clock() => _storedJobs.Select(job => job.Id).ShouldEqual([_recentJob]);

    sealed class FutureClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }
}
