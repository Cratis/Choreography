// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Cratis.Choreography.Storage.Sql.Jobs.Migrations;

/// <summary>
/// Adds execution fences without updating existing job or step rows.
/// </summary>
[DbContext(typeof(JobsDbContext))]
[Migration($"Cratis-Orleans-Jobs-{nameof(v1_1_0)}")]
public class v1_1_0 : Migration
{
    /// <inheritdoc/>
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(name: nameof(Job.ExecutionId), table: WellKnownTableNames.Jobs, nullable: true);
        migrationBuilder.AddColumn<Guid>(name: nameof(JobStep.ExecutionStamp), table: WellKnownTableNames.JobSteps, nullable: true);
    }

    /// <inheritdoc/>
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: nameof(Job.ExecutionId), table: WellKnownTableNames.Jobs);
        migrationBuilder.DropColumn(name: nameof(JobStep.ExecutionStamp), table: WellKnownTableNames.JobSteps);
    }
}
