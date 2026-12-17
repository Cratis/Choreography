// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.Sql.Jobs;

/// <summary>
/// Identifies the execution allowed to write a job's step dispatch journal.
/// </summary>
internal class JobDispatchExecution
{
    /// <summary>
    /// Gets or sets the job that owns the marker.
    /// </summary>
    public Guid JobId { get; set; }

    /// <summary>
    /// Gets or sets the latest journaled execution.
    /// </summary>
    public Guid ExecutionId { get; set; }

    /// <summary>
    /// Gets or sets whether this execution can write the journal.
    /// </summary>
    public bool Active { get; set; }
}
