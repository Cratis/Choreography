// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Cratis.Choreography.Storage.Sql.Jobs.Migrations;

#nullable disable
#pragma warning disable SA1600, SA1402, MA0048

/// <summary>
/// Adds the per-job execution marker for the dispatch journal.
/// </summary>
[DbContext(typeof(JobsDbContext))]
[Migration($"Cratis-Orleans-Jobs-{nameof(v1_4_0)}")]
public class v1_4_0 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.CreateTable(
        name: WellKnownTableNames.JobDispatchExecutions,
        columns: table => new
        {
            JobId = table.GuidColumn(migrationBuilder, nullable: false),
            ExecutionId = table.GuidColumn(migrationBuilder, nullable: false),
            Active = table.BoolColumn(migrationBuilder),
        },
        constraints: table => table.PrimaryKey($"PK_{WellKnownTableNames.JobDispatchExecutions}", row => row.JobId));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(WellKnownTableNames.JobDispatchExecutions);
}
