// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Defines how a job learns whether every silo that can run it or any of its steps writes step success markers before it removes a step row.
/// </summary>
public interface IJobStepSuccessEvidenceSupport
{
    /// <summary>
    /// Gets whether every silo that hosts the job class or one of its step classes writes step success markers.
    /// </summary>
    /// <param name="jobGrainType">The <see cref="GrainType"/> of the job.</param>
    /// <param name="stepTypes">The grain interface types of the steps the execution plans.</param>
    /// <returns>True when every such silo advertises the support, false when any does not or it cannot be told.</returns>
    bool IsSupportedByEverySilo(GrainType jobGrainType, IReadOnlyCollection<Type> stepTypes);

    /// <summary>
    /// Gets what is known about the support, telling a silo that was positively found not to write markers from a support that cannot be told.
    /// </summary>
    /// <param name="jobGrainType">The <see cref="GrainType"/> of the job.</param>
    /// <param name="stepTypes">The grain interface types of the steps; may be empty when only the job class is checked.</param>
    /// <returns>The <see cref="JobStepSuccessEvidenceSupportState"/>. The default reports Supported or Unknown, never Unsupported.</returns>
    JobStepSuccessEvidenceSupportState GetSupport(GrainType jobGrainType, IReadOnlyCollection<Type> stepTypes) =>
        IsSupportedByEverySilo(jobGrainType, stepTypes) ? JobStepSuccessEvidenceSupportState.Supported : JobStepSuccessEvidenceSupportState.Unknown;
}
