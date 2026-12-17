// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Choreography.Storage.Specs.Jobs.given;
using Cratis.Choreography.Storage.Sql.Jobs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Cratis.Choreography.Storage.Sql;

public class for_JobStepDispatchStorage : step_dispatch_contract
{
    readonly SqliteConnection _connection = new("Data Source=:memory:");
    IJobStepDispatchStorage? _dispatch;

    protected override IJobStepDispatchStorage Dispatch => _dispatch ??= Create();

    Task Because() => Exercise();

    void Destroy() => _connection.Dispose();

    IJobStepDispatchStorage Create()
    {
        // The migration is what creates the table, so this proves it as well as the storage.
        _connection.Open();
        var options = new DbContextOptionsBuilder<JobsDbContext>().UseSqlite(_connection).Options;
        using (var context = new JobsDbContext(options))
        {
            context.Database.Migrate();
        }
        return new Sql.Jobs.JobStepDispatchStorage(() => new JobsDbContext(options));
    }
}
