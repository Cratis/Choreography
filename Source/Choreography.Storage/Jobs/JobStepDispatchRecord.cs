// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// Represents the latest dispatch attempt of a step in a job execution.
/// </summary>
/// <param name="StepId">The step being dispatched.</param>
/// <param name="Attempt">The attempt number, starting at one.</param>
/// <param name="Confirmed">Whether the job received an acknowledgement of dispatch.</param>
/// <param name="Outcome">The terminal outcome, if known.</param>
/// <param name="Result">The opaque serialized result used when replaying a terminal outcome.</param>
/// <param name="Counted">Whether the job durably applied this attempt's outcome.</param>
/// <param name="Stage">The stage the step belongs to.</param>
/// <param name="PreviousOutcome">The previous attempt’s terminal result, if this record replaced it.</param>
public sealed record JobStepDispatchRecord(JobStepId StepId, int Attempt, bool Confirmed, JobStepDispatchOutcome? Outcome, string? Result, bool Counted, int Stage = 0, JobStepDispatchOutcome? PreviousOutcome = null);
