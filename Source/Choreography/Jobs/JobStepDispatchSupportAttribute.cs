// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Orleans.Metadata;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Advertises in the cluster manifest that a silo participates in the durable dispatch journal.
/// </summary>
/// <remarks>
/// The property lands in the grain properties of every job and step class, which every silo publishes in the cluster manifest. A
/// job only starts an journaled execution when every silo that hosts the job class or a planned step class carries it, so a silo of a
/// release without it never runs a step that requires a journaled outcome.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class JobStepDispatchSupportAttribute : Attribute, IGrainPropertiesProviderAttribute
{
    /// <summary>
    /// The grain property that advertises the support.
    /// </summary>
    public const string PropertyName = "cratis.jobs.step-dispatch";

    /// <summary>
    /// The value of <see cref="PropertyName"/> that this release advertises.
    /// </summary>
    public const string PropertyValue = "1";

    /// <inheritdoc/>
    public void Populate(IServiceProvider services, Type grainClass, GrainType grainType, Dictionary<string, string> properties) =>
        properties[PropertyName] = PropertyValue;
}
