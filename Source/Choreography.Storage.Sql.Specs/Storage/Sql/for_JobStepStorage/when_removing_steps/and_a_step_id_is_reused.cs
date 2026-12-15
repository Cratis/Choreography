// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Data.Common;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Sql.Jobs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Cratis.Choreography.Storage.Sql.for_JobStepStorage.when_removing_steps;

public class and_a_step_id_is_reused : given.job_steps_in_storage
{
    readonly Guid _oldExecution = Guid.NewGuid();
    readonly Guid _newExecution = Guid.NewGuid();
    readonly JobStepId _stepId = JobStepId.New();

    async Task Establish()
    {
        var step = AJobStepState(_jobId, _stepId, JobStepStatus.Failed);
        step.ExecutionStamp = _oldExecution;
        (await _storage.Save(_jobId, _stepId, step)).IsSuccess.ShouldBeTrue();
    }

    async Task Because()
    {
        var options = new DbContextOptionsBuilder<JobsDbContext>(_contextOptions)
            .AddInterceptors(new ReplaceBeforeDelete(_stepId, _newExecution))
            .Options;
        var cleanup = new JobStepStorage(() => new JobsDbContext(options));
        (await cleanup.RemoveAllForJob(_jobId, _oldExecution)).RethrowError();
    }

    [Fact]
    async Task should_leave_the_replacement_step()
    {
        var steps = (await _storage.GetForJob(_jobId)).AsT0;
        steps.Select(step => step.ExecutionStamp).ShouldEqual([(Guid?)_newExecution]);
    }

    sealed class ReplaceBeforeDelete(JobStepId stepId, Guid newExecution) : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await ReplaceStep(command, eventData.CommandSource, cancellationToken);
            return result;
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await ReplaceStep(command, eventData.CommandSource, cancellationToken);
            return result;
        }

        async Task ReplaceStep(DbCommand command, CommandSource source, CancellationToken cancellationToken)
        {
            if (source is not (CommandSource.SaveChanges or CommandSource.ExecuteDelete))
            {
                return;
            }

            // Apply the replacement just before the database executes the delete, after any prior selection.
            await using var replacement = command.Connection!.CreateCommand();
            replacement.Transaction = command.Transaction;
            replacement.CommandText = $"UPDATE {WellKnownTableNames.JobSteps} SET ExecutionStamp = $stamp WHERE JobStepId = $step";
            replacement.Parameters.Add(new SqliteParameter("$stamp", newExecution));
            replacement.Parameters.Add(new SqliteParameter("$step", stepId.Value));
            (await replacement.ExecuteNonQueryAsync(cancellationToken)).ShouldEqual(1);
        }
    }
}
