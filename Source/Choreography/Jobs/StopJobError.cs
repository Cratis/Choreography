// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// The type of errors that can occur when stopping a Job.
/// </summary>
public enum StopJobError
{
    /// <summary>
    /// Unknown error.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Job has been completed some way and cannot be stopped.
    /// </summary>
    JobIsCompleted = 1,

    /// <summary>
    /// Job is not running.
    /// </summary>
    JobIsNotRunning = 3,

    /// <summary>
    /// The stop could not be made durable, so the job was left as it was.
    /// </summary>
    CouldNotPersistStop = 4,

    /// <summary>
    /// Storage has no job with this identity, so there is nothing left to stop.
    /// </summary>
    JobNotFound = 5,
}
