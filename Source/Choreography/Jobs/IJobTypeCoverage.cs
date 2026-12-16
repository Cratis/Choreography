// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Determines whether an active silo advertises a job type.
/// </summary>
public interface IJobTypeCoverage
{
    /// <summary>
    /// Checks an active cluster snapshot for a job type.
    /// </summary>
    /// <param name="jobType">The persisted job type.</param>
    /// <returns>Whether the type is advertised, or null when coverage cannot be established.</returns>
    Task<bool?> IsAdvertised(JobType jobType);
}
