// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.for_Job.given;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_a_dispatch_reply_is_lost;

public class and_a_start_reply_is_lost_then_already_started_and_the_success_report_is_lost : for_Job.given.a_running_job_with_success_evidence
{
    int _startsOfTheWaitingStepAfterTheFirstTick;
    int _startsOfTheWaitingStepAfterTheSecondTick;

    protected override int? Window => 1;

    protected override void Arrange(int index, Mock<ISomeJobStep> step)
    {
        if (index == 0)
        {
            step.SetupSequence(_ => _.Start(It.IsAny<GrainId>()))
                .ThrowsAsync(new TimeoutException("The reply was lost"))
                .ReturnsAsync(StartJobStepError.AlreadyStarted);
        }
    }

    void Establish() => ReadAnswersFromStoredSteps();

    async Task Because()
    {
        CountStepsInStorage((JobStepStatus.Running, 1), (JobStepStatus.Scheduled, 1));
        await _job.RunWatchdog();
        _startsOfTheWaitingStepAfterTheFirstTick = StartsOf(1);

        // The step succeeded: its marker is recorded, its row is removed and its report never arrives.
        await RecordSuccessFor(0);
        _storedJobStepStates.Remove(StoredJobStep(_stepIds[0]));
        CountStepsInStorage((JobStepStatus.Scheduled, 1));
        await _job.RunWatchdog();
        _startsOfTheWaitingStepAfterTheSecondTick = StartsOf(1);

        await Succeed(1);
        await RecordSuccessFor(1);
        _storedJobStepStates.Remove(StoredJobStep(_stepIds[1]));
        CountStepsInStorage();
        await _job.RunWatchdog();
        await Succeed(0);
    }

    [Fact] void should_not_start_the_waiting_step_while_the_step_may_still_run() => _startsOfTheWaitingStepAfterTheFirstTick.ShouldEqual(0);
    [Fact] void should_start_the_waiting_step_once_the_step_is_settled_in_storage() => _startsOfTheWaitingStepAfterTheSecondTick.ShouldEqual(1);
    [Fact] void should_count_both_successes_once() => _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(2);
    [Fact] void should_not_count_a_failure() => _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);
    [Fact] void should_complete_the_job() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
    [Fact] void should_tell_the_job_that_all_steps_are_completed_once() => _job.AllStepsCompletedCount.ShouldEqual(1);
}
