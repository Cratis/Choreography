// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.for_Job.given;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_a_dispatch_reply_is_lost;

public class and_a_start_reply_is_lost_on_the_initial_start : for_Job.given.a_running_job_with_steps
{
    protected override int NumberOfSteps => 1;

    protected override void Arrange(int index, Mock<ISomeJobStep> step) =>
        step.Setup(_ => _.Start(It.IsAny<GrainId>())).ThrowsAsync(new TimeoutException("The reply was lost"));

    [Fact] void should_not_report_that_every_step_failed_starting() => _startResult.IsSuccess.ShouldBeTrue();
    [Fact] void should_not_count_a_failure() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);
    [Fact] void should_not_record_the_step_as_failed() => _steps[0].Verify(_ => _.ReportStatusChange(JobStepStatus.Failed), Times.Never);
    [Fact] void should_keep_the_job_running() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
}
