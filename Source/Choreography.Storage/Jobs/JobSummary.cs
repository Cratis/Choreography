// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// Represents stored job metadata that can be read without knowing the job's request type.
/// </summary>
/// <param name="Id">The job identity.</param>
/// <param name="Type">The persisted job type.</param>
/// <param name="Status">The current job status.</param>
/// <param name="Created">When the job was created.</param>
/// <param name="StatusChanges">The number of stored status changes.</param>
/// <param name="LastStatusChangeOccurred">When the last status change occurred, if any.</param>
/// <param name="ExecutionId">The execution identity, or null for a legacy job.</param>
public sealed record JobSummary(JobId Id, JobType Type, JobStatus Status, DateTimeOffset Created, int StatusChanges, DateTimeOffset? LastStatusChangeOccurred, Guid? ExecutionId)
{
    /// <summary>
    /// Gets whether the stored history confirms that a running job completed step dispatch initialization.
    /// </summary>
    public bool HasRunningCheckpoint { get; init; }

    /// <summary>
    /// Gets whether the last status change is a failure recorded by the unresolvable running job window.
    /// </summary>
    public bool WasFailedByUnresolvableJobWindow { get; init; }

    /// <summary>
    /// Creates a request-free summary from job state.
    /// </summary>
    /// <param name="job">The job state.</param>
    /// <returns>The summary.</returns>
    public static JobSummary FromState(JobState job)
    {
        var count = job.StatusChanges.Count;
        var latest = job.StatusChanges.LastOrDefault();
        return new(job.Id, job.Type, job.Status, job.Created, count, latest?.Occurred, job.ExecutionId)
        {
            HasRunningCheckpoint = job.Status is JobStatus.Running && HasRunningCheckpointIn(job.StatusChanges.Select(change => change.Status)),
            WasFailedByUnresolvableJobWindow = job.Status is JobStatus.Failed &&
                IsUnresolvableRunningFailure(job.Type, count > 1 ? job.StatusChanges[^2].Status : JobStatus.None, latest)
        };
    }

    /// <summary>
    /// Gets the persisted reason used when no host resolves a job's type.
    /// </summary>
    /// <param name="type">The job type.</param>
    /// <returns>The failure reason.</returns>
    public static string UnresolvableJobFailureMessage(JobType type) => $"Job type '{type}' is not registered on any host";

    /// <summary>
    /// Checks whether a status change records an unresolvable job window failure.
    /// </summary>
    /// <param name="type">The job type.</param>
    /// <param name="previous">The status before failure.</param>
    /// <param name="latest">The latest change.</param>
    /// <returns>Whether the running job failed because its type was unresolvable.</returns>
    public static bool IsUnresolvableRunningFailure(JobType type, JobStatus previous, JobStatusChanged? latest) =>
        latest is { Status: JobStatus.Failed } && (latest.ReasonCode is { } reason
            ? reason == JobFailureReason.UnresolvableJobWindow
            : previous is JobStatus.Running && latest.ExceptionMessages.Contains(UnresolvableJobFailureMessage(type), StringComparer.Ordinal));

    /// <summary>
    /// Checks whether startup was recorded before the job reached its current running status.
    /// </summary>
    /// <param name="statusHistory">The stored statuses in order.</param>
    /// <returns>Whether the history records the running checkpoint.</returns>
    public static bool HasRunningCheckpointIn(IEnumerable<JobStatus> statusHistory)
    {
        var started = false;
        var latest = JobStatus.None;
        foreach (var status in statusHistory)
        {
            started |= status is JobStatus.StartingSteps;
            latest = status;
        }
        return started && latest is JobStatus.Running;
    }
}
