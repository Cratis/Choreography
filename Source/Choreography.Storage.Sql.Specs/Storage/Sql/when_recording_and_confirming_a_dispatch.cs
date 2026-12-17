// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Data.Common;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Choreography.Storage.Sql.Jobs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;

namespace Cratis.Choreography.Storage.Sql;

public class when_recording_and_confirming_a_dispatch : Specification
{
    readonly SqliteConnection _connection = new("Data Source=:memory:");
    readonly DispatchStatements _statements = new();
    readonly JobId _job = JobId.New();
    readonly Guid _execution = Guid.NewGuid();
    readonly JobStepId _step = JobStepId.New();
    IJobStepDispatchStorage _storage;

    async Task Establish()
    {
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<JobsDbContext>()
            .UseSqlite(_connection).AddInterceptors(_statements).Options;
        var storage = new SqlJobsStorage(
            Substitute.For<IJobTypes>(),
            Options.Create(new SqlJobsStorageOptions { OptionsResolver = (_, _) => options }),
            Substitute.For<IServiceProvider>());
        _storage = storage.GetFor("scope", "namespace").StepDispatch!;
        var activated = await _storage.SetActiveExecution(_job, _execution);
        activated.RethrowError();
        activated.AsT0.ShouldBeTrue();
        _statements.Statements.Clear();
    }

    async Task Because()
    {
        var dispatched = await _storage.RecordDispatch(_job, _execution, _step, 1);
        dispatched.RethrowError();
        dispatched.AsT0.ShouldBeTrue();
        (await _storage.RecordConfirmed(_job, _execution, _step, 1)).RethrowError();
    }

    [Fact] void should_insert_one_intent() => _statements.Count("INSERT", WellKnownTableNames.JobStepDispatch).ShouldEqual(1);
    [Fact] void should_update_the_intent_once_to_confirm_it() => _statements.Count("UPDATE", WellKnownTableNames.JobStepDispatch).ShouldEqual(1);
    [Fact] void should_acquire_the_execution_fence_for_each_write() => _statements.Count("UPDATE", WellKnownTableNames.JobDispatchExecutions).ShouldEqual(2);
    [Fact] void should_read_the_intent_once() => _statements.Count("SELECT", WellKnownTableNames.JobStepDispatch).ShouldEqual(1);
    [Fact] void should_issue_five_statements_in_total() => _statements.Statements.Count.ShouldEqual(5);

    void Destroy() => _connection.Dispose();

    sealed class DispatchStatements : DbCommandInterceptor
    {
        public List<string> Statements { get; } = [];

        public int Count(string verb, string table) => Statements.Count(command =>
            command.StartsWith($"{verb} ", StringComparison.OrdinalIgnoreCase) && command.Contains($"\"{table}\"", StringComparison.Ordinal));

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Statements.AddRange(command.CommandText.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Statements.AddRange(command.CommandText.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            return ValueTask.FromResult(result);
        }
    }
}
