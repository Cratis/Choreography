// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Specs.Jobs.given;

namespace Cratis.Choreography.Storage.InMemory.for_JobStorage;

public class when_fencing_executions : execution_fencing
{
    protected override JobsStorage Storage { get; } = new(new JobStorage(Substitute.For<IJobTypes>()), new JobStepStorage());

    Task Because() => ExerciseFences();

    [Fact] void should_reload_and_replace_only_the_matching_failed_execution() => ReloadAndReplaceOnlyTheMatchingFailedExecution();
    [Fact] void should_persist_the_replacement_execution() => PersistTheReplacementExecution();
    [Fact] void should_not_create_a_missing_job() => NotCreateAMissingJob();
    [Fact] void should_remove_only_the_matching_terminal_execution_older_than_the_cutoff() => RemoveOnlyTheMatchingTerminalExecutionOlderThanTheCutoff();
    [Fact] void should_count_only_steps_of_the_execution_and_unstamped_steps() => CountOnlyStepsOfTheExecutionAndUnstampedSteps();
    [Fact] void should_recover_only_steps_of_the_execution_and_unstamped_steps() => RecoverOnlyStepsOfTheExecutionAndUnstampedSteps();
    [Fact] void should_leave_the_replacement_and_unstamped_steps() => LeaveTheReplacementAndUnstampedSteps();
    [Fact] void should_find_step_owners_for_orphan_cleanup() => FindStepOwnersForOrphanCleanup();

    void Destroy() => ((JobStorage)Storage.Jobs).Dispose();
}
