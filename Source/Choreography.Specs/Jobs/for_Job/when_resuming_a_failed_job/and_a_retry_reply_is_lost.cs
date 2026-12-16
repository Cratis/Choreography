// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class and_a_retry_reply_is_lost : given.a_running_job_with_success_evidence
{
    int _otherStartsBeforeSuccess;

    protected override int? Window => 1;
    protected override JobsOptions CreateOptions() => new() { MaxStepAttempts = 2, StepRetryBackoff = TimeSpan.Zero, StepLeaseTimeout = TimeSpan.Zero };

    void Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.Failed });
        StoredJobStep(_stepIds[1]).Status = JobStepStatus.Unknown;
        _steps[0].SetupSequence(step => step.Retry(It.IsAny<GrainId>(), 2))
            .ThrowsAsync(new TimeoutException())
            .ReturnsAsync(StartJobStepError.AlreadyStarted)
            .ReturnsAsync(StartJobStepError.Unknown)
            .ReturnsAsync(Result<StartJobStepError>.Success());
    }

    async Task Because()
    {
        await _job.ResumeFailed();
        await Fail(0);
        StoredJobStep(_stepIds[0]).Status = JobStepStatus.CompletedWithFailure;
        await _job.RetryDueSteps();
        CountStepsInStorage((JobStepStatus.CompletedWithFailure, 1), (JobStepStatus.Unknown, 1));
        await _job.RunWatchdog();
        await _job.RunWatchdog();
        await _job.RunWatchdog();
        _otherStartsBeforeSuccess = StartsOf(1);
        await RecordSuccessFor(0);
        _storedJobStepStates.Remove(StoredJobStep(_stepIds[0]));
        RequestWasReportedAs(2);
        await Succeed(0);
        await RecordSuccessFor(1);
        _storedJobStepStates.Remove(StoredJobStep(_stepIds[1]));
        await Succeed(1);
    }

    [Fact] void should_only_reconcile_the_same_retry_attempt() => _steps[0].Verify(step => step.Retry(It.IsAny<GrainId>(), 2), Times.Exactly(4));
    [Fact] void should_not_use_the_uncertain_attempts_slot() => _otherStartsBeforeSuccess.ShouldEqual(0);
    [Fact] void should_finish_successfully_once() => _job.WrittenStates.Count(state => state.Status is JobStatus.CompletedSuccessfully).ShouldEqual(1);
}
