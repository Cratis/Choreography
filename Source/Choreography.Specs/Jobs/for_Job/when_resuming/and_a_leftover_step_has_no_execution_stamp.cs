// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming;

public class and_a_leftover_step_has_no_execution_stamp : given.a_job_left_running
{
    Mock<given.ISomeJobStep> _leftover;

    void Establish()
    {
        _job.CurrentState.ExecutionId = Guid.NewGuid();
        var leftoverId = JobStepId.New();
        _leftover = AddJobStep(leftoverId);
        _leftover.Setup(step => step.Start(It.IsAny<GrainId>())).ReturnsAsync(StartJobStepError.AlreadyStarted);
        StoredJobStep(leftoverId).Status = JobStepStatus.Running;
    }

    async Task Because() => _result = await _job.Resume();

    [Fact] void should_still_resume_it_because_its_owner_is_unknown() => _leftover.Verify(step => step.Start(It.IsAny<GrainId>()), Times.Once);
}
