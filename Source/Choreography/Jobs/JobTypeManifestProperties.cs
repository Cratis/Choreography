// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Orleans.Metadata;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Advertises persisted job type names on their corresponding grain classes.
/// </summary>
/// <param name="jobTypes">The local job type registry.</param>
internal sealed class JobTypeManifestProperties(IJobTypes jobTypes) : IGrainPropertiesProvider
{
    /// <summary>The property containing a grain's persisted job type.</summary>
    internal const string JobTypeProperty = "cratis.choreography.job-type";

    /// <summary>The property indicating the silo can advertise job types.</summary>
    internal const string CoverageProperty = "cratis.choreography.job-type-coverage";

    /// <summary>The supported job type advertisement format.</summary>
    internal const string CoverageVersion = "1";

    /// <inheritdoc/>
    public void Populate(Type grainClass, GrainType grainType, Dictionary<string, string> properties)
    {
        if (grainClass == typeof(JobsManager))
        {
            // Distinguish silos with zero job types from older silos that never advertised them.
            properties[CoverageProperty] = CoverageVersion;
        }
        else if (typeof(IJob).IsAssignableFrom(grainClass) && jobTypes.GetFor(grainClass).TryGetResult(out var jobType))
        {
            properties[JobTypeProperty] = jobType.Value;
        }
    }
}
