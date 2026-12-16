// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class and_success_reports_are_lost : given.a_running_job_with_success_evidence
{
    int _waitingStepStartsWithoutEvidence;
    int _waitingStepStartsWithEvidence;

    protected override int? Window => 1;
    protected override JobsOptions CreateOptions() => new() { StepLeaseTimeout = TimeSpan.Zero };

    void Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.Failed });
        StoredJobStep(_stepIds[1]).Status = JobStepStatus.Unknown;
        _steps[0].Setup(step => step.Start(It.IsAny<GrainId>())).ThrowsAsync(new TimeoutException());
        _steps[1].Setup(step => step.Start(It.IsAny<GrainId>())).ReturnsAsync(StartJobStepError.Unknown);
    }

    async Task Because()
    {
        await _job.ResumeFailed();
        _steps[0].Setup(step => step.Start(It.IsAny<GrainId>())).ReturnsAsync(StartJobStepError.NotPrepared);
        _storedJobStepStates.Remove(StoredJobStep(_stepIds[0]));
        CountStepsInStorage((JobStepStatus.Unknown, 1));
        await _job.RunWatchdog();
        _waitingStepStartsWithoutEvidence = StartsOf(1);

        await RecordSuccessFor(0);
        await _job.RunWatchdog();
        _waitingStepStartsWithEvidence = StartsOf(1);

        await RecordSuccessFor(1);
        _storedJobStepStates.Remove(StoredJobStep(_stepIds[1]));
        _steps[1].Setup(step => step.Start(It.IsAny<GrainId>())).ReturnsAsync(StartJobStepError.Completed);
        CountStepsInStorage();
        await _job.RunWatchdog();
        await _job.RunWatchdog();
    }

    [Fact] void should_keep_the_slot_until_the_success_is_proven() => _waitingStepStartsWithoutEvidence.ShouldEqual(0);
    [Fact] void should_free_the_slot_when_the_success_is_proven() => _waitingStepStartsWithEvidence.ShouldEqual(1);
    [Fact] void should_durably_finish_each_step_once_without_its_report()
    {
        var completed = _job.WrittenStates[^1];
        completed.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
        completed.CompletedStepsCounted.ShouldEqual(_stepIds);
        completed.Progress.SuccessfulSteps.ShouldEqual(NumberOfSteps);
        _job.AllStepsCompletedCount.ShouldEqual(1);
    }
}
