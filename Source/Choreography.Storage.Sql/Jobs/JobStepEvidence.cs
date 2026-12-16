// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.EntityFrameworkCore;

namespace Cratis.Choreography.Storage.Sql.Jobs;

/// <summary>
/// Represents the entity for the durable success evidence of a planned step in one execution.
/// </summary>
[Index(nameof(JobId), nameof(ExecutionId))]
public class JobStepEvidence
{
    /// <summary>
    /// Gets or sets the job identifier.
    /// </summary>
    public Guid JobId { get; set; }

    /// <summary>
    /// Gets or sets the execution identifier.
    /// </summary>
    public Guid ExecutionId { get; set; }

    /// <summary>
    /// Gets or sets the job step identifier.
    /// </summary>
    public Guid JobStepId { get; set; }

    /// <summary>
    /// Gets or sets the stage the step is planned in.
    /// </summary>
    public int Stage { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the step completed successfully.
    /// </summary>
    public bool Succeeded { get; set; }
}
