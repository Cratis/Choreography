// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Choreography.Storage.Specs.Jobs.given;
using Cratis.Choreography.Storage.Sql.Jobs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cratis.Choreography.Storage.Sql;

public class for_JobStepDispatchStorage : step_dispatch_contract
{
    readonly SqliteConnection _connection = new("Data Source=:memory:");
    IJobStepDispatchStorage? _dispatch;

    protected override IJobStepDispatchStorage Dispatch => _dispatch ??= Create();

    Task Because() => Exercise();

    [Fact] void should_keep_the_first_outcome_and_checkpoint_on_a_resend() => KeepTheFirstOutcomeAndCheckpointOnAResend();
    [Fact] void should_checkpoint_an_outcome_once_and_never_checkpoint_an_unsettled_attempt() => CheckpointAnOutcomeOnceAndNeverCheckpointAnUnsettledAttempt();
    [Fact] void should_replace_the_attempt_and_reject_writes_from_a_stale_attempt_or_execution() => ReplaceTheAttemptAndRejectWritesFromAStaleAttemptOrExecution();
    [Fact] void should_not_recreate_a_retired_execution_from_a_late_outcome() => NotRecreateARetiredExecutionFromALateOutcome();
    [Fact] void should_reject_writes_to_surviving_intents_after_an_execution_is_replaced() => RejectWritesToSurvivingIntentsAfterAnExecutionIsReplaced();
    [Fact] void should_remove_only_the_requested_job() => RemoveOnlyTheRequestedJob();

    void Destroy() => _connection.Dispose();

    IJobStepDispatchStorage Create()
    {
        // Resolve the capability the same way a host does, against a fresh unprovisioned database.
        _connection.Open();
        var options = new DbContextOptionsBuilder<JobsDbContext>().UseSqlite(_connection).Options;
        var storage = new SqlJobsStorage(
            Substitute.For<IJobTypes>(),
            Options.Create(new SqlJobsStorageOptions { OptionsResolver = (_, _) => options }),
            Substitute.For<IServiceProvider>());
        return storage.GetFor("scope", "namespace").StepDispatch!;
    }
}
