// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming;

public class and_a_legacy_silo_reports_after_enrollment : given.a_job_with_a_durable_plan
{
    readonly IJobStepDispatchStorage _journal = new JobStepDispatchStorage();
    Result<JobError> _accepted;

    protected override IJobStepDispatchStorage CreateDispatchStore() => _journal;

    async Task Establish()
    {
        await _job.Start(new());
        _job.CurrentState.UsesStepDispatchJournal = true;
        var execution = _job.CurrentState.ExecutionId!.Value;
        (await _journal.SetActiveExecution(_jobId, execution)).AsT0.ShouldBeTrue();
        (await _journal.RecordDispatch(_jobId, execution, _firstId, 1)).AsT0.ShouldBeTrue();
        (await _journal.RecordConfirmed(_jobId, execution, _firstId, 1)).RethrowError();
    }

    async Task Because() => _accepted = await _job.OnStepSucceeded(_firstId, JobStepResult.Succeeded("from the older silo"));

    [Fact]
    async Task should_accept_the_legacy_callback_and_settle_its_journal_attempt()
    {
        _accepted.IsSuccess.ShouldBeTrue();
        _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(1);
        var record = (await _journal.ReadStep(_jobId, _job.CurrentState.ExecutionId!.Value, _firstId)).AsT0;
        record!.Outcome.ShouldEqual(JobStepDispatchOutcome.Succeeded);
        record.Counted.ShouldBeTrue();
    }
}
