// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_activating;

public class with_steps_from_different_executions : given.the_job
{
    void Establish()
    {
        _job.CurrentState.ExecutionId = Guid.NewGuid();
        _job.CurrentState.Status = JobStatus.Running;
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.StartingSteps });
        _job.CurrentState.Progress.TotalSteps = 3;

        var failed = StoredJobStep(JobStepId.New());
        failed.ExecutionStamp = Guid.NewGuid();
        failed.Status = JobStepStatus.Failed;
        var runningId = JobStepId.New();
        AddJobStep(runningId);
        var running = StoredJobStep(runningId);
        running.ExecutionStamp = _job.CurrentState.ExecutionId;
        running.Status = JobStepStatus.Running;
        StoredJobStep(JobStepId.New()).Status = JobStepStatus.CompletedWithFailure;
        CountStepsInStorage((JobStepStatus.Failed, 1), (JobStepStatus.Running, 1), (JobStepStatus.CompletedWithFailure, 1));
    }

    Task Because() => _job.OnActivateAsync(CancellationToken.None);

    [Fact] void should_count_the_unstamped_failure_but_not_the_old_failure() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(1);
    [Fact] void should_count_only_the_missing_step_as_successful() => _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(1);
}
