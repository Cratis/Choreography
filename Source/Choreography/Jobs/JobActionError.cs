// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// The reasons an action never reached a job grain, or failed there.
/// </summary>
enum JobActionError
{
    /// <summary>
    /// The job could not be read, its type is unknown or the action failed. The job may still be running.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Storage has no job with this identity.
    /// </summary>
    JobNotFound = 1,
}
