// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Storage.Jobs;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_cleaning_up_terminal_jobs;

public class with_a_job_restarted_after_it_was_selected : given.the_manager
{
    static readonly JobId _id = Guid.Parse("6f0f1c2e-0000-4000-8000-000000000011");

    readonly Guid _executionId = Guid.NewGuid();

    protected override JobsOptions CreateOptions() => new()
    {
        TerminalJobRetention = TimeSpan.FromHours(1),
        MaxTerminalJobsPerCleanup = 2
    };

    void Establish()
    {
        _storedJobs.Add(new JobState { Id = _id, ExecutionId = _executionId, Status = JobStatus.Failed, Created = DateTimeOffset.UtcNow.AddHours(-4) });

        _jobStepStorage.GetForJob(_id).Returns(Task.FromResult(Catch.Success<IImmutableList<JobStepState>>(
            [new() { Id = new(_id, JobStepId.New()) }])));

        // The conditional removal refuses because the job was restarted and is no longer terminal.
        _jobStorage.RemoveTerminal(_id, _executionId, Arg.Any<DateTimeOffset?>()).Returns(Task.FromResult(Catch.Success(false)));
    }

    Task Because() => _manager.CleanupDeadJobs();

    [Fact] void should_not_remove_the_steps_of_the_new_execution() => _jobStepStorage.DidNotReceive().RemoveAllForJob(_id, Arg.Any<Guid>());
    [Fact] void should_not_remove_unstamped_steps_when_the_row_was_not_removed() => _jobStepStorage.DidNotReceive().RemoveUnstampedForJob(_id, Arg.Any<IReadOnlyCollection<JobStepId>>());
    [Fact] void should_only_ask_for_the_conditional_removal() => _jobStorage.Received(1).RemoveTerminal(_id, _executionId, Arg.Any<DateTimeOffset?>());
}
