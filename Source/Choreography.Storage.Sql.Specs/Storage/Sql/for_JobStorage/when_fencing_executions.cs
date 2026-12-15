// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Choreography.Jobs;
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
    [Fact] void should_count_only_steps_of_the_execution_and_unstamped_steps() => CountOnlyStepsOfTheExecutionAndUnstampedSteps();
    [Fact] void should_recover_only_steps_of_the_execution_and_unstamped_steps() => RecoverOnlyStepsOfTheExecutionAndUnstampedSteps();
    [Fact] void should_leave_the_replacement_and_unstamped_steps() => LeaveTheReplacementAndUnstampedSteps();
    [Fact] void should_find_step_owners_for_orphan_cleanup() => FindStepOwnersForOrphanCleanup();

    void Destroy() => _connection.Dispose();

    JobsStorage CreateStorage()
    {
        _connection.Open();
        var options = new DbContextOptionsBuilder<JobsDbContext>().UseSqlite(_connection).Options;
        JobsDbContext CreateContext() => new(options);
        using var context = CreateContext();
        context.Database.Migrate();
        var serializerOptions = new JsonSerializerOptions();
        serializerOptions.Converters.Add(new ConceptAsJsonConverterFactory());
        return new(new JobStorage(CreateContext, Substitute.For<IJobTypes>(), serializerOptions), new JobStepStorage(CreateContext));
    }
}
