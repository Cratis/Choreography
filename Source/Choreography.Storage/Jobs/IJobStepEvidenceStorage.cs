// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Jobs.Stages;
using Cratis.Monads;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// Defines the storage for the durable per-execution evidence that a step completed successfully.
/// </summary>
/// <remarks>
/// A successful step removes its row, so the absence of a row is not proof of success. The step writes a marker here
/// before its row is removed, and the job finalizes success only when the markers cover the plan recorded for the execution.
/// Evidence is removed with its execution or job, never at a terminal status, because a retry reopens the same execution.
/// </remarks>
public interface IJobStepEvidenceStorage
{
    /// <summary>
    /// Records the steps planned for an execution. Insert-if-absent: an entry that already exists, including one that
    /// is already succeeded, is never reset.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> the plan belongs to.</param>
    /// <param name="executionId">The execution the plan belongs to.</param>
    /// <param name="steps">The planned steps with their stage.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> RecordPlan(JobId jobId, Guid executionId, IReadOnlyCollection<(JobStepId Id, JobStepStage Stage)> steps);

    /// <summary>
    /// Records that a step completed successfully. Idempotent, and a no-op when the execution has no plan entry for the step.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> of the job.</param>
    /// <param name="executionId">The execution the step ran in.</param>
    /// <param name="jobStepId"><see cref="JobStepId"/> of the step that succeeded.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> RecordSuccess(JobId jobId, Guid executionId, JobStepId jobStepId);

    /// <summary>
    /// Checks for a success marker for a specific step of an execution.
    /// </summary>
    /// <param name="jobId">The job owning the step.</param>
    /// <param name="executionId">The execution the evidence belongs to.</param>
    /// <param name="jobStepId">The step whose marker is required.</param>
    /// <returns>True only when the marker exists. Providers without per-step reads cannot prove success.</returns>
    Task<Catch<bool>> HasSucceeded(JobId jobId, Guid executionId, JobStepId jobStepId) => Task.FromResult(Catch.Success(false));

    /// <summary>
    /// Counts the planned and succeeded steps of an execution, per stage.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> of the job.</param>
    /// <param name="executionId">The execution to count.</param>
    /// <returns>The counts per stage; empty when nothing is recorded.</returns>
    Task<Catch<IReadOnlyList<JobStepEvidenceCount>>> Count(JobId jobId, Guid executionId);

    /// <summary>
    /// Removes the evidence of one execution.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> of the job.</param>
    /// <param name="executionId">The execution to remove the evidence of.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> RemoveForExecution(JobId jobId, Guid executionId);

    /// <summary>
    /// Removes the evidence of every execution of a job.
    /// </summary>
    /// <param name="jobId"><see cref="JobId"/> of the job.</param>
    /// <returns>Awaitable task.</returns>
    Task<Catch> RemoveForJob(JobId jobId);
}
