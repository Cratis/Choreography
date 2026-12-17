// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// Holds the state of a job.
/// </summary>
public class JobState
{
    /// <summary>
    /// Gets or sets the <see cref="JobId"/>.
    /// </summary>
    public JobId Id { get; set; } = JobId.NotSet;

    /// <summary>
    /// Gets or sets the details for a job.
    /// </summary>
    public JobDetails Details { get; set; } = JobDetails.NotSet;

    /// <summary>
    /// Gets or sets the <see cref="JobType"/>.
    /// </summary>
    public JobType Type { get; set; } = JobType.NotSet;

    /// <summary>
    /// Gets or sets the <see cref="JobStatus"/>.
    /// </summary>
    public JobStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the time that this job was created.
    /// </summary>
    public DateTimeOffset Created { get; set; } = DateTimeOffset.MinValue;

    /// <summary>
    /// Gets or sets the identity of this Start or Restart execution, or null for a pre-upgrade job.
    /// </summary>
    public Guid? ExecutionId { get; set; }

    /// <summary>
    /// Gets or sets collection of status changes that happened to the job.
    /// </summary>
    public IList<JobStatusChanged> StatusChanges { get; set; } = [];

    /// <summary>
    /// Gets or sets the <see cref="JobProgress"/>.
    /// </summary>
    public JobProgress Progress { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether a drain of the job has begun and not settled yet.
    /// </summary>
    /// <remarks>
    /// Written together with the stop that begins the drain, so a job that went away mid-drain completes it when it
    /// is activated again and is not resumed before then.
    /// </remarks>
    public bool DrainPending { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the current stop of the job has been finalized by running its stopped hook.
    /// </summary>
    /// <remarks>
    /// Any change of status clears it, so every stop is finalized once. A job written before this was introduced reads
    /// as not finalized, so a stopped job left behind by a silo that went away is finalized once when it is rehydrated.
    /// </remarks>
    public bool StopFinalized { get; set; }

    /// <summary>
    /// Gets or sets the steps whose stop the current execution of the job has counted.
    /// </summary>
    /// <remarks>
    /// Saved together with the count of stopped steps, so a step that reports its stop again - because it did not hear
    /// back, or because the job was activated again in between - is counted once per execution. An execution that
    /// begins anew starts with none. A job written before this was introduced reads with none counted.
    /// </remarks>
    public IList<JobStepId> StoppedStepsCounted { get; set; } = [];

    /// <summary>
    /// Gets or sets the steps whose success or failure was counted in an execution begun by a resume or reopen.
    /// </summary>
    /// <remarks>
    /// Entries are kept across resumes and CompletedWithFailures, and removed only when RetryFailed uncounts that
    /// failure. Custom storage providers must persist this list. State saved without it reads as empty.
    /// A never-resumed job records no entries.
    /// </remarks>
    public IList<JobStepId> CompletedStepsCounted { get; set; } = [];

    /// <summary>
    /// Gets or sets the complete step plan saved before preparing any step.
    /// </summary>
    /// <remarks>
    /// Null means no plan was saved, including jobs written before durable planning was introduced.
    /// An empty plan is distinct from a missing plan.
    /// </remarks>
    public IReadOnlyList<PlannedJobStep>? StepPlan { get; set; }

    /// <summary>
    /// Gets or sets whether the step plan is kept in <see cref="IJobStepPlanStorage"/> instead of in <see cref="StepPlan"/>.
    /// </summary>
    /// <remarks>
    /// True only while the job is preparing or starting its steps, for a plan too large for the job document. It is
    /// false once the job is running. Storage that cannot keep a plan separately never sets it.
    /// </remarks>
    public bool HasStoredStepPlan { get; set; }

    /// <summary>
    /// Gets or sets the incarnation of the external plan this job published, retained through running and completion.
    /// </summary>
    /// <remarks>
    /// Persisted before saving the plan. Null means this job has not published an external plan.
    /// Storage providers must preserve this member to fence loading and cleanup against reuse of the job id.
    /// </remarks>
    public Guid? StoredStepPlanIncarnation { get; set; }

    /// <summary>
    /// Gets or sets the execution whose step plan was recorded as success evidence, or null when none was.
    /// </summary>
    /// <remarks>
    /// Null reads as no evidence, and the execution then uses the legacy completion inference. Custom storage
    /// providers must persist this member.
    /// </remarks>
    public Guid? SuccessEvidenceExecutionId { get; set; }

    /// <summary>
    /// Gets or sets the number of steps in the plan recorded as success evidence, or null when none was.
    /// </summary>
    /// <remarks>
    /// Written once per execution and never rewritten by recovery. Null reads as no evidence. Custom storage
    /// providers must persist this member.
    /// </remarks>
    public int? PlannedSteps { get; set; }

    /// <summary>
    /// Gets or sets whether the current execution enrolled in the durable dispatch journal.
    /// </summary>
    public bool UsesStepDispatchJournal { get; set; }

    /// <summary>
    /// Gets or sets the dispatch decisions saved atomically with progress, until the journal can checkpoint them.
    /// </summary>
    public IReadOnlyList<AppliedJobStepDispatch> AppliedStepDispatches { get; set; } = [];

    /// <summary>
    /// Gets or sets the request associated with the job.
    /// </summary>
    public IJobRequest Request { get; set; } = default!;

    /// <summary>
    /// Whether the job is preparing to be started or is in a running state.
    /// </summary>
    public bool IsPreparingOrRunning => Status is JobStatus.Running or JobStatus.PreparingJob or JobStatus.PreparingSteps or JobStatus.StartingSteps;

    /// <summary>
    /// Copies the scalar fields so the in-memory provider can fence a conditional write or delete against a stable value.
    /// </summary>
    /// <returns>A shallow copy that retains the runtime type.</returns>
    internal JobState CopyForStorage() => (JobState)MemberwiseClone();
}
