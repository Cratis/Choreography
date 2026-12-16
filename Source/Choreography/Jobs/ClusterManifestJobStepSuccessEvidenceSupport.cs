// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Represents an <see cref="IJobStepSuccessEvidenceSupport"/> that reads the support from the cluster manifest.
/// </summary>
/// <remarks>
/// A silo that lacks the support is one whose manifest lists the job class without
/// <see cref="JobStepSuccessEvidenceSupportAttribute.PropertyName"/>, which is what a silo of an older release publishes. During a
/// rolling upgrade an execution therefore records no success evidence until the last older silo has left the cluster.
/// </remarks>
/// <param name="manifestProvider">The <see cref="IClusterManifestProvider"/> to read the manifest from.</param>
public class ClusterManifestJobStepSuccessEvidenceSupport(IClusterManifestProvider manifestProvider) : IJobStepSuccessEvidenceSupport
{
    /// <inheritdoc/>
    public bool IsSupportedByEverySilo(GrainType jobGrainType)
    {
        var silos = manifestProvider.Current.Silos;
        var hosting = 0;
        foreach (var manifest in silos.Values)
        {
            if (!manifest.Grains.TryGetValue(jobGrainType, out var properties))
            {
                continue;
            }

            hosting++;
            if (!properties.Properties.TryGetValue(JobStepSuccessEvidenceSupportAttribute.PropertyName, out var value) ||
                value != JobStepSuccessEvidenceSupportAttribute.PropertyValue)
            {
                return false;
            }
        }

        return hosting > 0;
    }
}
