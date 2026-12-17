// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.for_Job.given;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_a_dispatch_reply_is_lost;

public class and_a_non_windowed_failed_start_is_not_counted_again : for_Job.given.a_running_job_with_steps
{
    protected override int NumberOfSteps => 2;

    protected override void Arrange(int index, Mock<ISomeJobStep> step)
    {
        if (index == 0)
        {
            step.Setup(_ => _.Start(It.IsAny<GrainId>())).ReturnsAsync(StartJobStepError.UnrecoverableFailedState);
        }
    }

    void Establish()
    {
        ReadAnswersFromStoredSteps();
        StoredJobStep(_stepIds[0]).Status = JobStepStatus.Failed;
        StoredJobStep(_stepIds[0]).ExecutionStamp = _job.CurrentState.ExecutionId;
        CountStepsInStorage((JobStepStatus.Failed, 1), (JobStepStatus.Running, 1));
    }

    async Task Because() => await _job.RunWatchdog();

    [Fact] void should_count_the_failed_start_once() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(1);
}
