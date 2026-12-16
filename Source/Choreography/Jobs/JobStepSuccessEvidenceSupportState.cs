// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Represents what is known about whether the silos hosting a job write step success markers.
/// </summary>
public enum JobStepSuccessEvidenceSupportState
{
    /// <summary>
    /// It cannot be told, so nothing may be concluded from it.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Every silo that hosts the job or its steps writes step success markers.
    /// </summary>
    Supported = 1,

    /// <summary>
    /// A silo that hosts the job or a step was positively found not to write step success markers.
    /// </summary>
    Unsupported = 2
}
