// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Storage.Sql.Jobs;

/// <summary>
/// Represents the current dispatch attempt for a step in a job execution.
/// </summary>
internal class JobStepDispatch
{
    /// <summary>
    /// Gets or sets the job ID.
    /// </summary>
    public Guid JobId { get; set; }

    /// <summary>
    /// Gets or sets the execution ID.
    /// </summary>
    public Guid ExecutionId { get; set; }

    /// <summary>
    /// Gets or sets the step ID.
    /// </summary>
    public Guid StepId { get; set; }

    /// <summary>
    /// Gets or sets the current attempt number.
    /// </summary>
    public int Attempt { get; set; }

    /// <summary>
    /// Gets or sets the ordinal of the step's stage.
    /// </summary>
    public int Stage { get; set; }

    /// <summary>
    /// Gets or sets whether dispatch was acknowledged.
    /// </summary>
    public bool Confirmed { get; set; }

    /// <summary>
    /// Gets or sets the current attempt's terminal outcome, if one was recorded.
    /// </summary>
    public JobStepDispatchOutcome? Outcome { get; set; }

    /// <summary>
    /// Gets or sets the previous attempt's outcome when the step is retried.
    /// </summary>
    public JobStepDispatchOutcome? PreviousOutcome { get; set; }

    /// <summary>
    /// Gets or sets the serialized outcome payload.
    /// </summary>
    public string? Result { get; set; }

    /// <summary>
    /// Gets or sets whether the job applied the outcome.
    /// </summary>
    public bool Counted { get; set; }
}
