// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_cleaning_up_terminal_jobs;

public class with_a_job_restarted_after_it_was_selected : given.the_manager
{
    static readonly JobId _id = Guid.Parse("6f0f1c2e-0000-4000-8000-000000000011");

    protected override JobsOptions CreateOptions() => new()
    {
        TerminalJobRetention = TimeSpan.FromHours(1),
        MaxTerminalJobsPerCleanup = 2
    };

    void Establish()
    {
        _storedJobs.Add(new JobState { Id = _id, Status = JobStatus.Failed, Created = DateTimeOffset.UtcNow.AddHours(-4) });

        // By the time the cleanup acts, the job was restarted and has left the terminal status.
        var restarted = new JobState { Id = _id, Status = JobStatus.PreparingJob, Created = DateTimeOffset.UtcNow };
        _jobStorage.GetJob(_id).Returns(Task.FromResult<Cratis.Monads.Catch<JobState, Storage.Jobs.JobError>>(restarted));
    }

    Task Because() => _manager.CleanupDeadJobs();

    [Fact] void should_not_remove_the_steps_of_the_new_execution() => _jobStepStorage.DidNotReceive().RemoveAllForJob(_id);
    [Fact] void should_not_remove_the_job() => _jobStorage.DidNotReceive().RemoveTerminal(_id);
}
