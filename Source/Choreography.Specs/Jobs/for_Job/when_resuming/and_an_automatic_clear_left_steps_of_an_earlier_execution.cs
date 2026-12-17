// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming;

public class and_an_automatic_clear_left_steps_of_an_earlier_execution : given.a_job_left_running
{
    Mock<given.ISomeJobStep> _leftover;

    void Establish()
    {
        _job.CurrentState.ExecutionId = Guid.NewGuid();
        StoredJobStep(_unfinishedId).ExecutionStamp = _job.CurrentState.ExecutionId;

        // The automatic clear deleted the completed job but its stamped step cleanup failed, and the job ID was reused.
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

    [Fact] void should_resume_the_unfinished_step_of_this_execution() => _unfinished.Verify(step => step.Start(It.IsAny<GrainId>()), Times.Once);
    [Fact] void should_not_start_the_step_of_the_earlier_execution() => _leftover.Verify(step => step.Start(It.IsAny<GrainId>()), Times.Never);
    [Fact] void should_not_count_its_failure() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);
}
