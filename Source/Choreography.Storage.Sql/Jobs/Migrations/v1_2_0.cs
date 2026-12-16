// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Arc.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Cratis.Choreography.Storage.Sql.Jobs.Migrations;

#nullable disable
#pragma warning disable SA1600, SA1402, MA0048

/// <summary>
/// Adds the table holding step success evidence. Existing tables and rows are not touched.
/// </summary>
[DbContext(typeof(JobsDbContext))]
[Migration($"Cratis-Orleans-Jobs-{nameof(v1_2_0)}")]
public class v1_2_0 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: WellKnownTableNames.JobStepEvidence,
            columns: table => new
            {
                JobId = table.GuidColumn(migrationBuilder, nullable: false),
                ExecutionId = table.GuidColumn(migrationBuilder, nullable: false),
                JobStepId = table.GuidColumn(migrationBuilder, nullable: false),
                Stage = table.NumberColumn<int>(migrationBuilder),
                Succeeded = table.BoolColumn(migrationBuilder),
            },
            constraints: table => table.PrimaryKey($"PK_{WellKnownTableNames.JobStepEvidence}", x => new { x.JobId, x.ExecutionId, x.JobStepId }));

        migrationBuilder.CreateIndex(
            name: $"IX_{WellKnownTableNames.JobStepEvidence}_JobId_ExecutionId",
            table: WellKnownTableNames.JobStepEvidence,
            columns: ["JobId", "ExecutionId"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: WellKnownTableNames.JobStepEvidence);
}
