// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// Optional durable dispatch journal for reconciling job step attempts independently of active and failed step rows.
/// </summary>
public interface IJobStepDispatchStorage
{
    /// <summary>
    /// Sets the execution allowed to write this job's dispatch journal without deleting earlier records.
    /// Only the job owner may advance this fence, before it replaces an execution or dispatches its first step.
    /// </summary>
    /// <param name="jobId">The job that owns the journal.</param>
    /// <param name="executionId">The execution allowed to write.</param>
    /// <returns>True if the execution is active; false if a different execution is still active.</returns>
    Task<Catch<bool>> SetActiveExecution(JobId jobId, Guid executionId);

    /// <summary>
    /// Closes this execution to writes without removing its records or affecting another active execution.
    /// </summary>
    /// <param name="jobId">The job that owns the journal.</param>
    /// <param name="executionId">The execution being fenced.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> FenceExecution(JobId jobId, Guid executionId);

    /// <summary>
    /// Records a dispatch before it is sent. A newer attempt replaces the prior record atomically; a resend preserves the record unchanged.
    /// </summary>
    /// <param name="jobId">The job dispatching the step.</param>
    /// <param name="executionId">The execution being dispatched.</param>
    /// <param name="stepId">The step being dispatched.</param>
    /// <param name="attempt">The attempt being dispatched.</param>
    /// <param name="stage">The stage the step belongs to.</param>
    /// <returns>True if the requested execution and attempt are current; false if either is obsolete.</returns>
    Task<Catch<bool>> RecordDispatch(JobId jobId, Guid executionId, JobStepId stepId, int attempt, int stage = 0);

    /// <summary>
    /// Acknowledges the specified current attempt, without changing its outcome or checkpoint.
    /// </summary>
    /// <param name="jobId">The job that dispatched the step.</param>
    /// <param name="executionId">The execution that dispatched the step.</param>
    /// <param name="stepId">The step that was dispatched.</param>
    /// <param name="attempt">The attempt that was acknowledged.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> RecordConfirmed(JobId jobId, Guid executionId, JobStepId stepId, int attempt);

    /// <summary>
    /// Records a terminal outcome for the current attempt only. Does not insert dispatch records or replace an outcome.
    /// </summary>
    /// <param name="jobId">The job that dispatched the step.</param>
    /// <param name="executionId">The execution that dispatched the step.</param>
    /// <param name="stepId">The step that ran or confirmed it was not launched.</param>
    /// <param name="attempt">The attempt that produced the outcome.</param>
    /// <param name="outcome">The terminal outcome.</param>
    /// <param name="result">The opaque serialized result for replay.</param>
    /// <returns>True if the requested outcome and payload were recorded; false if there is no matching unsettled dispatch
    /// or the payload exceeded the store's limit and it recorded <see cref="JobStepDispatchOutcome.ResultTooLarge"/> instead.</returns>
    Task<Catch<bool>> RecordOutcome(JobId jobId, Guid executionId, JobStepId stepId, int attempt, JobStepDispatchOutcome outcome, string? result);

    /// <summary>
    /// Checkpoints a current outcome, only after the job persisted the action it took on that outcome.
    /// </summary>
    /// <param name="jobId">The job that applied the outcome.</param>
    /// <param name="executionId">The execution the outcome belongs to.</param>
    /// <param name="stepId">The step whose outcome was applied.</param>
    /// <param name="attempt">The attempt that produced the outcome.</param>
    /// <returns>True if the outcome was checkpointed; false if already checkpointed or not eligible.</returns>
    Task<Catch<bool>> RecordCounted(JobId jobId, Guid executionId, JobStepId stepId, int attempt);

    /// <summary>
    /// Reads the latest dispatch records for an execution, with the attempt, outcome and checkpoint read together for each step.
    /// </summary>
    /// <param name="jobId">The job to read.</param>
    /// <param name="executionId">The execution to read.</param>
    /// <returns>The dispatch records.</returns>
    Task<Catch<IReadOnlyList<JobStepDispatchRecord>>> Read(JobId jobId, Guid executionId);

    /// <summary>
    /// Reads the latest record for a single step, or null if no dispatch has been recorded.
    /// </summary>
    /// <param name="jobId">The job to read.</param>
    /// <param name="executionId">The execution to read.</param>
    /// <param name="stepId">The step to read.</param>
    /// <returns>The current dispatch record.</returns>
    Task<Catch<JobStepDispatchRecord?>> ReadStep(JobId jobId, Guid executionId, JobStepId stepId);

    /// <summary>
    /// Removes the dispatch records of an execution. A subsequent outcome from the retired execution cannot recreate them.
    /// </summary>
    /// <param name="jobId">The job to remove dispatch records for.</param>
    /// <param name="executionId">The execution to remove dispatch records for.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> RemoveForExecution(JobId jobId, Guid executionId);

    /// <summary>
    /// Removes the dispatch records of all executions of a job.
    /// </summary>
    /// <param name="jobId">The job to remove dispatch records for.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> RemoveForJob(JobId jobId);
}
