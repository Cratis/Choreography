// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Storage.Specs.Jobs.given;

/// <summary>
/// The behavior every <see cref="IJobStepEvidenceStorage"/> provider has to give, exercised once per provider.
/// </summary>
public abstract class step_evidence_contract : Specification
{
    readonly JobId _job = JobId.New();
    readonly JobId _otherJob = JobId.New();
    readonly Guid _execution = Guid.NewGuid();
    readonly Guid _retriedExecution = Guid.NewGuid();
    readonly JobStepId _first = JobStepId.New();
    readonly JobStepId _second = JobStepId.New();
    readonly JobStepId _third = JobStepId.New();
    IReadOnlyList<JobStepEvidenceCount> _afterPlanning;
    IReadOnlyList<JobStepEvidenceCount> _afterSuccesses;
    IReadOnlyList<JobStepEvidenceCount> _afterReplanning;
    IReadOnlyList<JobStepEvidenceCount> _unknownExecution;
    IReadOnlyList<JobStepEvidenceCount> _otherExecutionAfterRemoval;
    IReadOnlyList<JobStepEvidenceCount> _otherJobAfterRemoval;
    IReadOnlyList<JobStepEvidenceCount> _executionAfterRemovingTheJob;
    bool _succeededStepHasMarker;
    bool _waitingStepHasMarker;
    bool _otherExecutionHasMarker;
    bool _otherJobHasMarker;

    protected abstract IJobStepEvidenceStorage Evidence { get; }

    protected async Task Exercise()
    {
        (await Evidence.RecordPlan(_job, _execution, [(_first, new JobStepStage(0)), (_second, new JobStepStage(0)), (_third, new JobStepStage(1))])).RethrowError();
        _afterPlanning = await Counts(_job, _execution);

        // A success for a step the plan does not have records nothing, and a repeat records nothing more.
        (await Evidence.RecordSuccess(_job, _execution, JobStepId.New())).RethrowError();
        (await Evidence.RecordSuccess(_job, _execution, _first)).RethrowError();
        (await Evidence.RecordSuccess(_job, _execution, _first)).RethrowError();
        _afterSuccesses = await Counts(_job, _execution);

        // Planning again - a retry or a recovered preparation - never resets what already succeeded.
        (await Evidence.RecordPlan(_job, _execution, [(_first, new JobStepStage(0)), (_second, new JobStepStage(0)), (_third, new JobStepStage(1))])).RethrowError();
        _afterReplanning = await Counts(_job, _execution);
        _unknownExecution = await Counts(_job, Guid.NewGuid());

        (await Evidence.RecordPlan(_job, _retriedExecution, [(_first, new JobStepStage(0))])).RethrowError();
        (await Evidence.RecordPlan(_otherJob, _execution, [(_first, new JobStepStage(0))])).RethrowError();
        _succeededStepHasMarker = await HasSucceeded(_job, _execution, _first);
        _waitingStepHasMarker = await HasSucceeded(_job, _execution, _second);
        _otherExecutionHasMarker = await HasSucceeded(_job, _retriedExecution, _first);
        _otherJobHasMarker = await HasSucceeded(_otherJob, _execution, _first);
        (await Evidence.RemoveForExecution(_job, _execution)).RethrowError();
        _otherExecutionAfterRemoval = await Counts(_job, _retriedExecution);
        _otherJobAfterRemoval = await Counts(_otherJob, _execution);

        (await Evidence.RemoveForJob(_job)).RethrowError();
        _executionAfterRemovingTheJob = await Counts(_job, _retriedExecution);
    }

    protected void CountPlannedAndNoSuccessesAfterPlanning() =>
        Describe(_afterPlanning).ShouldEqual("0:2/0;1:1/0");

    protected void CountOnlyTheSucceededPlannedStep() =>
        Describe(_afterSuccesses).ShouldEqual("0:2/1;1:1/0");

    protected void KeepSucceededStepsWhenPlannedAgain() => Describe(_afterReplanning).ShouldEqual(Describe(_afterSuccesses));

    protected void ReadOnlyTheExactJobExecutionAndStepMarker()
    {
        _succeededStepHasMarker.ShouldBeTrue();
        _waitingStepHasMarker.ShouldBeFalse();
        _otherExecutionHasMarker.ShouldBeFalse();
        _otherJobHasMarker.ShouldBeFalse();
    }

    protected void CountNothingForAnUnknownExecution() => _unknownExecution.ShouldBeEmpty();

    protected void RemoveOnlyTheEvidenceOfTheExecution()
    {
        _otherExecutionAfterRemoval.Count.ShouldEqual(1);
        _otherJobAfterRemoval.Count.ShouldEqual(1);
    }

    protected void RemoveEveryExecutionOfTheJob() => _executionAfterRemovingTheJob.ShouldBeEmpty();

    static string Describe(IReadOnlyList<JobStepEvidenceCount> counts) =>
        string.Join(';', counts.Select(_ => $"{_.Stage.Value}:{_.Planned}/{_.Succeeded}"));

    async Task<bool> HasSucceeded(JobId job, Guid execution, JobStepId step)
    {
        var found = await Evidence.HasSucceeded(job, execution, step);
        found.RethrowError();
        return found.AsT0;
    }

    async Task<IReadOnlyList<JobStepEvidenceCount>> Counts(JobId job, Guid execution)
    {
        var counted = await Evidence.Count(job, execution);
        counted.RethrowError();
        return counted.AsT0;
    }
}
