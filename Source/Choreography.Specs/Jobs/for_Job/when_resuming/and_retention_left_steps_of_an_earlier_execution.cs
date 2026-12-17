// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming;

public class and_retention_left_steps_of_an_earlier_execution : given.a_job_with_a_durable_plan
{
    Mock<given.ISomeJobStep> _leftover;

    async Task Establish()
    {
        _job.StepsToPrepare.RemoveAll(step => step.Id == _laterId);
        await _job.Start(new());
        await ActivateFrom(JobStatus.StartingSteps);

        // Retention removed the earlier job but its step cleanup failed, and the job ID was reused.
        var earlier = Guid.NewGuid();
        var runningId = JobStepId.New();
        _leftover = AddJobStep(runningId);
        _leftover.Setup(step => step.Start(It.IsAny<GrainId>())).ReturnsAsync(StartJobStepError.AlreadyStarted);
        var running = StoredJobStep(runningId);
        running.ExecutionStamp = earlier;
        running.Status = JobStepStatus.Running;
        var failed = StoredJobStep(JobStepId.New());
        failed.ExecutionStamp = earlier;
        failed.Status = JobStepStatus.CompletedWithFailure;
    }

    async Task Because() => _result = await _job.Resume();

    [Fact] void should_not_start_the_step_of_the_earlier_execution() => _leftover.Verify(step => step.Start(It.IsAny<GrainId>()), Times.Never);
    [Fact] void should_not_count_its_failure() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);
    [Fact] void should_finish_startup() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
}
