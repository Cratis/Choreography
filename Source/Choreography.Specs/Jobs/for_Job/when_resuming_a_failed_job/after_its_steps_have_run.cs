// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class after_its_steps_have_run : given.a_running_job_with_success_evidence
{
    readonly given.SomeAdmission _admission = given.SomeAdmission.Admitting();
    Result<StartJobError> _restart;
    Result<ResumeJobSuccess, ResumeJobError> _resume;
    Guid _execution;
    int _startsBeforeTheReport;
    int _completionsBeforeTheReport;

    protected override int NumberOfSteps => 3;
    protected override int? Window => 1;
    protected override JobsOptions CreateOptions() => new() { StepLeaseTimeout = TimeSpan.Zero };

    async Task Establish()
    {
        _execution = _job.CurrentState.ExecutionId!.Value;
        Admit(_admission);
        StoredJobStep(_stepIds[2]).Status = JobStepStatus.Unknown;
        await RecordSuccessFor(0);
        _storedJobStepStates.Remove(StoredJobStep(_stepIds[0]));
        await Succeed(0);
        _job.CurrentState.CompletedStepsCounted = [_stepIds[0]];
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.Failed });

        _steps[1].Setup(step => step.Start(It.IsAny<GrainId>())).ThrowsAsync(new TimeoutException());
        _steps[2].Setup(step => step.Start(It.IsAny<GrainId>())).ReturnsAsync(StartJobStepError.Unknown);
    }

    async Task Because()
    {
        _restart = await _job.Restart();
        _resume = await _job.ResumeFailed();
        await Succeed(0); // The first report may be delivered again after the reopen.
        _startsBeforeTheReport = StartsOf(2);
        await RecordSuccessFor(1);
        _storedJobStepStates.Remove(StoredJobStep(_stepIds[1]));
        await Succeed(1);
        await RecordSuccessFor(2);
        _storedJobStepStates.Remove(StoredJobStep(_stepIds[2]));
        CountStepsInStorage();
        await _job.RunWatchdog(); // The final success is queued behind a dispatch whose answer was lost.
        _completionsBeforeTheReport = _job.AllStepsCompletedCount;
        await Succeed(2);
        await Succeed(1);
        await Succeed(2);
    }

    [Fact] void should_still_refuse_a_fresh_restart() => ((StartJobError)_restart).ShouldEqual(StartJobError.StepsMayHaveRun);
    [Fact] void should_report_the_uncertain_resume_dispatch() => (_resume.TryGetError(out var error) && error.IsT1).ShouldBeTrue();
    [Fact] void should_ask_admission_once() => _admission.Asked.Count.ShouldEqual(1);
    [Fact] void should_not_replan() => _job.PrepareStepsCount.ShouldEqual(1);
    [Fact] void should_not_start_the_completed_step_again() => StartsOf(0).ShouldEqual(1);
    [Fact] void should_ask_the_unfinished_step_to_continue() => StartsOf(1).ShouldEqual(2);
    [Fact] void should_not_start_another_step_before_the_uncertain_dispatch_reports() => _startsBeforeTheReport.ShouldEqual(0);
    [Fact] void should_not_finalize_before_the_queued_success() => _completionsBeforeTheReport.ShouldEqual(0);
    [Fact] void should_keep_the_execution() => _job.CurrentState.ExecutionId.ShouldEqual(_execution);
    [Fact] void should_keep_the_evidence_bound_to_the_execution() => _job.CurrentState.SuccessEvidenceExecutionId.ShouldEqual(_execution);
    [Fact] void should_durably_complete_each_step_exactly_once()
    {
        var completed = _job.WrittenStates[^1];
        completed.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
        completed.CompletedStepsCounted.ShouldEqual(_stepIds);
        completed.Progress.SuccessfulSteps.ShouldEqual(NumberOfSteps);
        _job.HandledStepResults.ShouldEqual(_stepIds);
        _job.AllStepsCompletedCount.ShouldEqual(1);
    }
}
