// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Choreography.Storage.Specs.Jobs.given;

namespace Cratis.Choreography.Storage.InMemory;

public class for_JobStepEvidenceStorage : step_evidence_contract
{
    readonly JobStepEvidenceStorage _evidence = new();

    protected override IJobStepEvidenceStorage Evidence => _evidence;

    Task Because() => Exercise();

    [Fact] void should_count_the_planned_steps_with_no_successes() => CountPlannedAndNoSuccessesAfterPlanning();
    [Fact] void should_count_only_the_succeeded_planned_step() => CountOnlyTheSucceededPlannedStep();
    [Fact] void should_read_only_the_exact_job_execution_and_step_marker() => ReadOnlyTheExactJobExecutionAndStepMarker();
    [Fact] void should_not_reset_a_success_when_planned_again() => KeepSucceededStepsWhenPlannedAgain();
    [Fact] void should_count_nothing_for_an_unknown_execution() => CountNothingForAnUnknownExecution();
    [Fact] void should_remove_only_the_evidence_of_the_execution() => RemoveOnlyTheEvidenceOfTheExecution();
    [Fact] void should_remove_every_execution_of_the_job() => RemoveEveryExecutionOfTheJob();
}
