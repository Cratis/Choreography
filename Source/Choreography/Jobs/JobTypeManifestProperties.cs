// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;
using Orleans.Configuration;
using Orleans.Metadata;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Advertises persisted job type names on their corresponding grain classes.
/// </summary>
/// <param name="jobTypes">The local job type registry.</param>
/// <param name="grainTypes">The grain classes that appear in the silo manifest.</param>
internal sealed class JobTypeManifestProperties(IJobTypes jobTypes, IOptions<GrainTypeOptions> grainTypes) : IGrainPropertiesProvider
{
    /// <summary>The property containing a grain's persisted job type.</summary>
    internal const string JobTypeProperty = "cratis.choreography.job-type";

    /// <summary>The property indicating the silo can advertise job types.</summary>
    internal const string CoverageProperty = "cratis.choreography.job-type-coverage";

    /// <summary>The supported job type advertisement format.</summary>
    internal const string CoverageVersion = "2";

    /// <inheritdoc/>
    public void Populate(Type grainClass, GrainType grainType, Dictionary<string, string> properties)
    {
        if (grainClass == typeof(JobsManager))
        {
            // Verify the whole manifest, not just the classes Orleans has already visited.
            if (CanVerifyManifest())
            {
                properties[CoverageProperty] = CoverageVersion;
            }
        }
        else if (IsJob(grainClass) && GetVerifiedJobType(grainClass) is { } jobType)
        {
            properties[JobTypeProperty] = jobType.Value;
        }
    }

    static bool IsJob(Type grainClass) => grainClass != typeof(NullJob) && typeof(IJob).IsAssignableFrom(grainClass);

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Reads existing grain registrations without registering or activating them.")]
    bool CanVerifyManifest() => grainTypes.Value.Classes.Where(IsJob).All(type => GetVerifiedJobType(type) is not null);

    JobType? GetVerifiedJobType(Type grainClass)
    {
        // An instance-defined interface cannot be verified from manifest inputs alone.
        if (typeof(IGrainType).IsAssignableFrom(grainClass))
        {
            return null;
        }

        var interfaces = grainClass.GetConventionalGrainInterfaces().Take(2).ToArray();
        if (interfaces is not [var grainInterface] || !grainInterface.IsInterface ||
            !jobTypes.GetFor(grainClass).TryGetResult(out var jobType))
        {
            return null;
        }

        return IsRegisteredInterface(grainInterface, jobType) ? jobType : null;
    }

    bool IsRegisteredInterface(Type grainInterface, JobType jobType) =>
        jobTypes.GetFor(grainInterface).TryGetResult(out var fromInterface) && fromInterface == jobType &&
        jobTypes.GetClrTypeFor(jobType).TryGetResult(out var registeredInterface) && registeredInterface == grainInterface;
}
