// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.given;

/// <summary>
/// A hand written <see cref="IJobStepSuccessEvidenceSupport"/>, because a mocking library cannot proxy its default member.
/// </summary>
/// <param name="supported">Tells whether every silo writes markers.</param>
/// <param name="state">Tells what is known about the support.</param>
public class FakeSuccessEvidenceSupport(Func<bool> supported, Func<JobStepSuccessEvidenceSupportState> state) : IJobStepSuccessEvidenceSupport
{
    /// <summary>
    /// Gets the step types of every <see cref="IsSupportedByEverySilo"/> call.
    /// </summary>
    public List<IReadOnlyCollection<Type>> SupportedCalls { get; } = [];

    /// <inheritdoc/>
    public bool IsSupportedByEverySilo(GrainType jobGrainType, IReadOnlyCollection<Type> stepTypes)
    {
        SupportedCalls.Add(stepTypes);
        return supported();
    }

    /// <inheritdoc/>
    public JobStepSuccessEvidenceSupportState GetSupport(GrainType jobGrainType, IReadOnlyCollection<Type> stepTypes) => state();
}
