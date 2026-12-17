// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Storage.Specs.Jobs.given;

/// <summary>
/// A shared dispatch journal contract, exercised against each provider.
/// </summary>
public abstract class step_dispatch_contract : Specification
{
    readonly JobId _job = JobId.New();
    readonly JobId _otherJob = JobId.New();
    readonly Guid _execution = Guid.NewGuid();
    readonly Guid _retiredExecution = Guid.NewGuid();
    readonly JobStepId _step = JobStepId.New();
    JobStepDispatchRecord? _first;
    JobStepDispatchRecord? _retry;
    bool _firstOutcome;
    bool _secondOutcome;
    bool _staleAttempt;
    bool _unknownExecution;
    bool _counted;
    bool _countedAgain;
    bool _countedBeforeOutcome;
    bool _recreatedRetiredExecution;
    int _retiredRows;
    int _remainingJobRows;
    int _remainingOtherJobRows;

    protected abstract IJobStepDispatchStorage Dispatch { get; }

    protected async Task Exercise()
    {
        (await Dispatch.RecordDispatch(_job, _execution, _step, 1)).AsT0.ShouldBeTrue();
        _countedBeforeOutcome = (await Dispatch.RecordCounted(_job, _execution, _step, 1)).AsT0;
        _firstOutcome = (await Dispatch.RecordOutcome(_job, _execution, _step, 1, JobStepDispatchOutcome.Failed, "first")).AsT0;
        _secondOutcome = (await Dispatch.RecordOutcome(_job, _execution, _step, 1, JobStepDispatchOutcome.Succeeded, "second")).AsT0;
        _counted = (await Dispatch.RecordCounted(_job, _execution, _step, 1)).AsT0;
        _countedAgain = (await Dispatch.RecordCounted(_job, _execution, _step, 1)).AsT0;
        (await Dispatch.RecordConfirmed(_job, _execution, _step, 1)).RethrowError();
        (await Dispatch.RecordDispatch(_job, _execution, _step, 1)).AsT0.ShouldBeTrue();
        _first = (await Dispatch.Read(_job, _execution)).AsT0.Single();

        (await Dispatch.RecordDispatch(_job, _execution, _step, 2)).AsT0.ShouldBeTrue();
        (await Dispatch.RecordDispatch(_job, _execution, _step, 1)).AsT0.ShouldBeFalse();
        _staleAttempt = (await Dispatch.RecordOutcome(_job, _execution, _step, 1, JobStepDispatchOutcome.Succeeded, null)).AsT0;
        _unknownExecution = (await Dispatch.RecordOutcome(_job, Guid.NewGuid(), _step, 2, JobStepDispatchOutcome.Succeeded, null)).AsT0;
        (await Dispatch.RecordCounted(_job, _execution, _step, 1)).AsT0.ShouldBeFalse();
        (await Dispatch.RecordConfirmed(_job, _execution, _step, 1)).RethrowError();
        _retry = (await Dispatch.Read(_job, _execution)).AsT0.Single();

        _ = (await Dispatch.RecordDispatch(_job, _retiredExecution, _step, 2)).AsT0;
        _ = (await Dispatch.RecordDispatch(_otherJob, _execution, _step, 2)).AsT0;
        (await Dispatch.RemoveForExecution(_job, _retiredExecution)).RethrowError();
        _recreatedRetiredExecution = (await Dispatch.RecordOutcome(_job, _retiredExecution, _step, 2, JobStepDispatchOutcome.Succeeded, null)).AsT0;
        _retiredRows = (await Dispatch.Read(_job, _retiredExecution)).AsT0.Count;
        (await Dispatch.Read(_job, _execution)).AsT0.Count.ShouldEqual(1);
        (await Dispatch.RemoveForJob(_job)).RethrowError();
        _remainingJobRows = (await Dispatch.Read(_job, _execution)).AsT0.Count;
        _remainingOtherJobRows = (await Dispatch.Read(_otherJob, _execution)).AsT0.Count;
    }

    [Fact]
    void should_keep_the_first_outcome_and_checkpoint_on_a_resend()
    {
        _firstOutcome.ShouldBeTrue();
        _secondOutcome.ShouldBeFalse();
        _first.ShouldEqual(new JobStepDispatchRecord(_step, 1, true, JobStepDispatchOutcome.Failed, "first", true));
    }

    [Fact]
    void should_checkpoint_an_outcome_once_and_never_checkpoint_an_unsettled_attempt()
    {
        _countedBeforeOutcome.ShouldBeFalse();
        _counted.ShouldBeTrue();
        _countedAgain.ShouldBeFalse();
    }

    [Fact]
    void should_replace_the_attempt_and_reject_writes_from_a_stale_attempt_or_execution()
    {
        _staleAttempt.ShouldBeFalse();
        _unknownExecution.ShouldBeFalse();
        _retry.ShouldEqual(new JobStepDispatchRecord(_step, 2, false, null, null, false, PreviousOutcome: JobStepDispatchOutcome.Failed));
    }

    [Fact]
    void should_not_recreate_a_retired_execution_from_a_late_outcome()
    {
        _recreatedRetiredExecution.ShouldBeFalse();
        _retiredRows.ShouldEqual(0);
    }

    [Fact]
    void should_remove_only_the_requested_job()
    {
        _remainingJobRows.ShouldEqual(0);
        _remainingOtherJobRows.ShouldEqual(1);
    }
}
