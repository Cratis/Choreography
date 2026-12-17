// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Choreography.Storage.Specs.Jobs.given;
using Cratis.Choreography.Storage.Sql.Jobs;
using Cratis.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Cratis.Choreography.Storage.Sql.for_JobStorage;

public class when_fencing_executions : execution_fencing
{
    readonly SqliteConnection _connection = new("Data Source=:memory:");
    JobsStorage? _storage;

    protected override JobsStorage Storage => _storage ??= CreateStorage();

    Task Because() => ExerciseFences();

    [Fact] void should_reload_and_replace_only_the_matching_failed_execution() => ReloadAndReplaceOnlyTheMatchingFailedExecution();
    [Fact] void should_persist_the_replacement_execution() => PersistTheReplacementExecution();
    [Fact] void should_not_create_a_missing_job() => NotCreateAMissingJob();
    [Fact] void should_remove_only_the_matching_terminal_execution_older_than_the_cutoff() => RemoveOnlyTheMatchingTerminalExecutionOlderThanTheCutoff();
    [Fact] void should_count_steps_that_may_belong_to_the_execution_being_restarted() => CountStepsThatMayBelongToTheExecutionBeingRestarted();
    [Fact] void should_leave_the_replacement_and_unstamped_steps() => LeaveTheReplacementAndUnstampedSteps();
    [Fact] void should_find_step_owners_for_orphan_cleanup() => FindStepOwnersForOrphanCleanup();
    [Fact] Task should_remove_only_the_observed_terminal_checkpoint() => RemoveOnlyTheObservedTerminalCheckpoint();
    [Fact] void should_advertise_fenced_removal_but_not_ordered_window_summaries() =>
        Storage.JobWindow!.Capabilities.ShouldEqual(JobWindowCapabilities.ConditionalFail | JobWindowCapabilities.FencedRemoval | JobWindowCapabilities.ReasonCode);
    [Fact] Task should_page_over_terminal_metadata_for_unknown_types() => ReadTerminalMetadataWithinTheSweep(supportsOrderedSummaries: false);
    [Fact] Task should_fence_window_failure_and_removal_across_resume() => FenceWindowFailureAndRemovalAcrossResume();
    [Fact] Task should_read_legacy_failure_without_reason_code() => ReadLegacyFailureWithoutReasonCode(RemoveReasonCodeField);
    [Fact] Task should_remove_only_unstamped_steps_for_the_job() => RemoveOnlyUnstampedStepsForTheJob();
    [Fact] Task should_remove_only_captured_steps_that_are_still_unstamped() => RemoveOnlyCapturedUnstampedSteps();

    void Destroy() => _connection.Dispose();

    async Task RemoveReasonCodeField(JobId id)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = "UPDATE Jobs SET StateJson = json_remove(StateJson, '$.statusChanges[1].reasonCode') WHERE Id = $id COLLATE NOCASE";
        command.Parameters.AddWithValue("$id", id.Value.ToString());
        (await command.ExecuteNonQueryAsync()).ShouldEqual(1);
    }

    JobsStorage CreateStorage()
    {
        _connection.Open();
        var options = new DbContextOptionsBuilder<JobsDbContext>().UseSqlite(_connection).Options;
        JobsDbContext CreateContext() => new(options);
        using var context = CreateContext();
        context.Database.Migrate();
        var serializerOptions = new JsonSerializerOptions();
        serializerOptions.Converters.Add(new ConceptAsJsonConverterFactory());
        var jobs = new JobStorage(CreateContext, Substitute.For<IJobTypes>(), serializerOptions);
        return new(jobs, new JobStepStorage(CreateContext)) { JobWindow = jobs };
    }
}
