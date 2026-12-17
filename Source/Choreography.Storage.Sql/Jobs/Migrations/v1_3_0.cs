// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Cratis.Choreography.Storage.Sql.Jobs.Migrations;

#nullable disable
#pragma warning disable SA1600, SA1402, MA0048

/// <summary>
/// Adds the durable step dispatch journal without changing existing jobs or steps.
/// </summary>
[DbContext(typeof(JobsDbContext))]
[Migration($"Cratis-Orleans-Jobs-{nameof(v1_3_0)}")]
public class v1_3_0 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.CreateTable(
        name: WellKnownTableNames.JobStepDispatch,
        columns: table => new
        {
            JobId = table.GuidColumn(migrationBuilder, nullable: false),
            ExecutionId = table.GuidColumn(migrationBuilder, nullable: false),
            StepId = table.GuidColumn(migrationBuilder, nullable: false),
            Attempt = table.NumberColumn<int>(migrationBuilder),
            Stage = table.NumberColumn<int>(migrationBuilder),
            Confirmed = table.BoolColumn(migrationBuilder),
            Outcome = table.Column<int>(nullable: true),
            PreviousOutcome = table.Column<int>(nullable: true),
            Result = table.Column<string>(nullable: true),
            Counted = table.BoolColumn(migrationBuilder),
        },
        constraints: table => table.PrimaryKey($"PK_{WellKnownTableNames.JobStepDispatch}", row => new { row.JobId, row.ExecutionId, row.StepId }));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(WellKnownTableNames.JobStepDispatch);
}
