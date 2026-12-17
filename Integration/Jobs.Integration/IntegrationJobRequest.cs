// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.Integration;

/// <summary>
/// Request for <see cref="IntegrationJob"/> - the same authoring shape the getting-started documentation shows.
/// </summary>
/// <param name="Items">One step runs per item.</param>
[GenerateSerializer]
public record IntegrationJobRequest([Id(0)] IReadOnlyList<string> Items) : IJobRequest
{
    /// <summary>
    /// Gets whether steps use the job's scope and namespace instead of shared storage.
    /// </summary>
    [Id(1)]
    public bool UseScopedStepKeys { get; init; }
}
