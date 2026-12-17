// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Storage;

/// <summary>
/// Represents the job and job step storage for a specific scope and namespace.
/// </summary>
/// <param name="Jobs">The <see cref="IJobStorage"/> for the scope.</param>
/// <param name="JobSteps">The <see cref="IJobStepStorage"/> for the scope.</param>
public record JobsStorage(IJobStorage Jobs, IJobStepStorage JobSteps)
{
    /// <summary>
    /// Gets the <see cref="IJobStepPlanStorage"/> for the scope, or null when the storage keeps every step plan inside the job document.
    /// </summary>
    public IJobStepPlanStorage? StepPlans { get; init; }

    /// <summary>
    /// Gets the <see cref="IJobStepEvidenceStorage"/> for the scope, or null when the storage keeps no durable step success evidence.
    /// </summary>
    /// <remarks>
    /// Null makes every execution use the legacy completion inference. A provider that sets it must also persist
    /// <see cref="JobState.SuccessEvidenceExecutionId"/> and <see cref="JobState.PlannedSteps"/>.
    /// </remarks>
    public IJobStepEvidenceStorage? StepEvidence { get; init; }

    /// <summary>
    /// Gets the optional durable step dispatch journal for the scope.
    /// </summary>
    public IJobStepDispatchStorage? StepDispatch { get; init; }

    /// <summary>
    /// Gets the optional storage capability for the unresolvable job window.
    /// </summary>
    public IJobWindowStorage? JobWindow { get; init; }
}
