// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Microsoft.Extensions.DependencyInjection;
using Orleans.Metadata;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Represents an <see cref="IJobStepSuccessEvidenceSupport"/> that reads the support from the cluster manifest.
/// </summary>
/// <remarks>
/// A silo that lacks the support is one whose manifest lists the job class or a planned step class without
/// <see cref="JobStepSuccessEvidenceSupportAttribute.PropertyName"/>, which is what a silo of an older release publishes. During a
/// rolling upgrade an execution therefore records no success evidence until the last older silo has left the cluster.
/// </remarks>
/// <param name="manifestProvider">The <see cref="IClusterManifestProvider"/> to read the manifest from.</param>
/// <param name="services">The <see cref="IServiceProvider"/> used to resolve the grain type of a step interface.</param>
public class ClusterManifestJobStepSuccessEvidenceSupport(IClusterManifestProvider manifestProvider, IServiceProvider services) : IJobStepSuccessEvidenceSupport
{
    /// <inheritdoc/>
    public bool IsSupportedByEverySilo(GrainType jobGrainType, IReadOnlyCollection<Type> stepTypes) =>
        GetSupport(jobGrainType, stepTypes) is JobStepSuccessEvidenceSupportState.Supported;

    /// <inheritdoc/>
    public JobStepSuccessEvidenceSupportState GetSupport(GrainType jobGrainType, IReadOnlyCollection<Type> stepTypes)
        => GetSupport(jobGrainType, stepTypes, JobStepSuccessEvidenceSupportAttribute.PropertyName, JobStepSuccessEvidenceSupportAttribute.PropertyValue);

    /// <summary>
    /// Determines whether all silos hosting the given grain types advertise a capability.
    /// </summary>
    /// <param name="jobGrainType">The grain type of the job.</param>
    /// <param name="stepTypes">The step interfaces used by the job.</param>
    /// <param name="propertyName">The manifest property advertising the capability.</param>
    /// <param name="propertyValue">The value that indicates support for the capability.</param>
    /// <returns>The observed support state.</returns>
    internal JobStepSuccessEvidenceSupportState GetSupport(GrainType jobGrainType, IReadOnlyCollection<Type> stepTypes, string propertyName, string propertyValue)
    {
        // A silo that hosts a step class but not the job class can still remove a step row without a marker,
        // so the step grain types are checked as well. A type that cannot be resolved cannot be proven.
        var grainTypes = new List<GrainType> { jobGrainType };
        try
        {
            var interfaceResolver = services.GetService<GrainInterfaceTypeResolver>();
            var grainResolver = services.GetService<GrainInterfaceTypeToGrainTypeResolver>();
            foreach (var stepType in stepTypes.Distinct())
            {
                if (interfaceResolver is null || grainResolver is null)
                {
                    return JobStepSuccessEvidenceSupportState.Unknown;
                }

                grainTypes.Add(grainResolver.GetGrainType(interfaceResolver.GetGrainInterfaceType(stepType)));
            }
        }
        catch
        {
            return JobStepSuccessEvidenceSupportState.Unknown;
        }

        var silos = manifestProvider.Current.Silos;
        foreach (var grainType in grainTypes.Distinct())
        {
            var hosting = 0;
            foreach (var manifest in silos.Values)
            {
                if (!manifest.Grains.TryGetValue(grainType, out var properties))
                {
                    continue;
                }

                hosting++;
                if (!properties.Properties.TryGetValue(propertyName, out var value) ||
                    value != propertyValue)
                {
                    return JobStepSuccessEvidenceSupportState.Unsupported;
                }
            }

            if (hosting == 0)
            {
                return JobStepSuccessEvidenceSupportState.Unknown;
            }
        }

        return JobStepSuccessEvidenceSupportState.Supported;
    }
}
