// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Error types for when a job cannot be resumed.
/// </summary>
public enum CannotResumeJobError
{
    /// <summary>
    /// Unknown error.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Job has not been prepared and started beforehand.
    /// </summary>
    JobIsNotPrepared = 1,

    /// <summary>
    /// Job cannot be resumed.
    /// </summary>
    JobCannotBeResumed = 2,

    /// <summary>
    /// A registered <see cref="IJobAdmission"/> refused the job, so it did not resume.
    /// </summary>
    NotAdmitted = 3,

    /// <summary>
    /// Preparation or startup was interrupted without a durable step plan. Replanning is unsafe.
    /// </summary>
    MissingStepPlan = 4,

    /// <summary>
    /// The job was not failed; nothing was done.
    /// </summary>
    NotFailed = 5,
}
