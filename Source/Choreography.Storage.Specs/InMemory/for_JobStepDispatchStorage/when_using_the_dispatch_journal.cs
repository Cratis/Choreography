// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Choreography.Storage.Specs.Jobs.given;

namespace Cratis.Choreography.Storage.Specs.InMemory.for_JobStepDispatchStorage;

public class when_using_the_dispatch_journal : step_dispatch_contract
{
    readonly JobsStorage _storage = new InMemoryJobsStorage(Substitute.For<IJobTypes>()).GetFor("scope", "namespace");

    protected override IJobStepDispatchStorage Dispatch => _storage.StepDispatch!;

    Task Because() => Exercise();

    [Fact] void should_keep_the_first_outcome_and_checkpoint_on_a_resend() => KeepTheFirstOutcomeAndCheckpointOnAResend();
    [Fact] void should_checkpoint_an_outcome_once_and_never_checkpoint_an_unsettled_attempt() => CheckpointAnOutcomeOnceAndNeverCheckpointAnUnsettledAttempt();
    [Fact] void should_replace_the_attempt_and_reject_writes_from_a_stale_attempt_or_execution() => ReplaceTheAttemptAndRejectWritesFromAStaleAttemptOrExecution();
    [Fact] void should_not_recreate_a_retired_execution_from_a_late_outcome() => NotRecreateARetiredExecutionFromALateOutcome();
    [Fact] void should_reject_writes_to_surviving_intents_after_an_execution_is_replaced() => RejectWritesToSurvivingIntentsAfterAnExecutionIsReplaced();
    [Fact] void should_remove_only_the_requested_job() => RemoveOnlyTheRequestedJob();
}
