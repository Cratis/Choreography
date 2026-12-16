// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Orleans.Metadata;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Determines job type coverage from the Orleans manifests of active silos.
/// </summary>
/// <param name="manifestProvider">The cluster manifest provider.</param>
/// <param name="grainFactory">The grain factory used to read cluster membership.</param>
internal sealed class ClusterJobTypeCoverage(IClusterManifestProvider manifestProvider, IGrainFactory grainFactory) : IJobTypeCoverage
{
    /// <inheritdoc/>
    public async Task<bool?> IsAdvertised(JobType jobType)
    {
        try
        {
            var hosts = await grainFactory.GetGrain<IManagementGrain>(0).GetHosts(true);
            var silos = manifestProvider.Current.Silos;
            if (hosts.Count == 0)
            {
                return null;
            }

            var advertised = false;
            foreach (var address in hosts.Keys)
            {
                if (!silos.TryGetValue(address, out var manifest) || !SupportsJobTypeCoverage(manifest))
                {
                    return null;
                }

                advertised |= manifest.Grains.Values.Any(grain =>
                    grain.Properties.TryGetValue(JobTypeManifestProperties.JobTypeProperty, out var name) && name == jobType.Value);
            }
            return advertised;
        }
        catch (Exception)
        {
            // Membership or manifest discovery is not a reason to fail a job.
            return null;
        }
    }

    static bool SupportsJobTypeCoverage(GrainManifest manifest) => manifest.Grains.Values.Any(grain =>
        grain.Properties.TryGetValue(JobTypeManifestProperties.CoverageProperty, out var version) &&
        version == JobTypeManifestProperties.CoverageVersion);
}
