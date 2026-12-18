// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// The type of error that occurred while starting <see cref="IJob{TRequest}"/>.
/// </summary>
public enum StartJobError
{
    /// <summary>
    /// Unknown error occurred.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Some job steps failed to prepare.
    /// </summary>
    CouldNotPrepareJobSteps = 1,

    /// <summary>
    /// Some job steps failed to start and count as failed; the job keeps running until its remaining steps finish.
    /// Also returned when no step in the first stage starts, but that stage continues on failure and a later stage starts.
    /// </summary>
    FailedStartingSomeJobSteps = 2,

    /// <summary>
    /// No step of the job started, so the job is not running.
    /// </summary>
    AllJobStepsFailedStarting = 3,

    /// <summary>
    /// There were no prepared job steps.
    /// </summary>
    NoJobStepsToStart = 4,

    /// <summary>
    /// The job has already been started and successfully been prepared before.
    /// </summary>
    AlreadyBeenPrepared = 5,

    /// <summary>
    /// The job has already completed and cannot be started again.
    /// </summary>
    AlreadyCompleted = 6,

    /// <summary>
    /// A registered <see cref="IJobAdmission"/> refused the job, so it did not start.
    /// </summary>
    NotAdmitted = 7,

    /// <summary>
    /// A step request cannot round-trip with the JSON serializer options used for durable recovery.
    /// </summary>
    InvalidStepPlan = 8,

    /// <summary>
    /// The job is not failed, so there is nothing to restart.
    /// </summary>
    NotFailed = 9,

    /// <summary>
    /// The job failed after its steps had started, or a step has persisted progress, so a step may have done its work
    /// and the job cannot run again under its identity.
    /// </summary>
    StepsMayHaveRun = 10,

    /// <summary>
    /// The job is still finalizing its previous completion, which a restart would have to race, so it can be tried again shortly.
    /// </summary>
    CompletionPending = 11,

    /// <summary>
    /// The stored failed execution was removed or changed before it could be restarted.
    /// </summary>
    RestartConflict = 12,

    /// <summary>
    /// The jobs storage refused the job's scope and namespace, for example because its database belongs to another tenant.
    /// </summary>
    NamespaceRefused = 13,
}
