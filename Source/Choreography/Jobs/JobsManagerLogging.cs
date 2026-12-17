// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Jobs;

#pragma warning disable SA1600 // Elements should be documented
#pragma warning disable MA0048 // File name must match type name
#pragma warning disable SA1402 // File may only contain a single type

public static partial class JobsManagerLogMessages
{
    [LoggerMessage(LogLevel.Debug, "Rehydrating jobs system")]
    public static partial void Rehydrating(this ILogger<JobsManager> logger);

    [LoggerMessage(LogLevel.Debug, "Starting job {JobId}")]
    public static partial void StartingJob(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Debug, "Resuming job {JobId}")]
    public static partial void ResumingJob(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Error while resuming job {JobId}")]
    public static partial void ErrorResumingJob(this ILogger<JobsManager> logger, Exception ex, JobId jobId);

    [LoggerMessage(LogLevel.Debug, "Stopping job {JobId}")]
    public static partial void StoppingJob(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Debug, "Retrying failed steps of job {JobId}")]
    public static partial void RetryingFailedSteps(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Debug, "Deleting job {JobId}")]
    public static partial void DeletingJob(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Debug, "Job {JobId} completed with status {Status}")]
    public static partial void JobCompleted(this ILogger<JobsManager> logger, JobId jobId, JobStatus status);

    [LoggerMessage(LogLevel.Warning, "An unknown error occurred in Job {JobId}")]
    public static partial void UnknownError(this ILogger<JobsManager> logger, Exception exception, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "An unknown error occurred")]
    public static partial void UnknownError(this ILogger<JobsManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Job {JobId} could not be found")]
    public static partial void JobCouldNotBeFound(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Debug, "Job {JobId} cannot be removed or stopped because it is completed")]
    public static partial void JobIsCompletedAndCannotBeRemovedOrStopped(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Debug, "Job {JobId} is already being removed")]
    public static partial void JobIsAlreadyBeingRemoved(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Job {JobId} is cannot be stopped because it is not running")]
    public static partial void JobCannotBeStoppedIsNotRunning(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Job {JobId} failed to be removed")]
    public static partial void FailedToRemoveJob(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Job {JobId} an error occurred while performing action. {JobError}")]
    public static partial void JobErrorOccurred(this ILogger<JobsManager> logger, JobId jobId, JobError jobError);

    [LoggerMessage(LogLevel.Warning, "Job {JobId} an error occurred while resuming job steps. {JobSteps}")]
    public static partial void FailedToResumeJobSteps(this ILogger<JobsManager> logger, JobId jobId, IEnumerable<JobStepId> jobSteps);

    [LoggerMessage(LogLevel.Debug, "Job {JobId} cannot be resumed because it is running")]
    public static partial void CannotResumeJobBecauseAlreadyRunning(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Debug, "Resuming job {JobId} only if it is running")]
    public static partial void ResumingJobIfRunning(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Information, "Job {JobId} was not resumed because it is not running")]
    public static partial void NotResumingJobBecauseItIsNotRunning(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Debug, "Job {JobId} cannot be resumed because it is completed")]
    public static partial void CannotResumeJobBecauseCompleted(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Job {JobId} encountered error : {Error}")]
    public static partial void JobErrorOccurred(this ILogger<JobsManager> logger, JobId jobId, Storage.Jobs.JobError error);

    [LoggerMessage(LogLevel.Warning, "Unable to get jobs of type {JobType}. Encountered error : {Error}")]
    public static partial void UnableToGetJobs(this ILogger<JobsManager> logger, Type jobType, Storage.Jobs.JobError error);

    [LoggerMessage(LogLevel.Warning, "The scan for jobs of unregistered types to fail reached its {PageLimit}-page limit")]
    public static partial void UnresolvableJobFailureScanLimitReached(this ILogger<JobsManager> logger, int pageLimit);

    [LoggerMessage(LogLevel.Warning, "UnresolvableJobWindow is ignored because job storage does not support terminal removal fenced by status history")]
    public static partial void UnresolvableJobWindowRequiresFencedTerminalRemoval(this ILogger<JobsManager> logger);

    [LoggerMessage(LogLevel.Warning, "Unable to check whether job storage supports terminal removal fenced by status history")]
    public static partial void FailedToProbeFencedTerminalRemoval(this ILogger<JobsManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "UnresolvableJobWindow is ignored because job storage lacks capabilities: {MissingCapabilities}")]
    public static partial void UnresolvableJobWindowRequiresCapabilities(this ILogger<JobsManager> logger, JobWindowCapabilities missingCapabilities);

    [LoggerMessage(LogLevel.Warning, "Job {JobId} of type {JobType} in status {Status} is waiting for an active host known to advertise its type")]
    public static partial void WaitingForHostThatKnowsJobType(this ILogger<JobsManager> logger, JobId jobId, JobType jobType, JobStatus status);

    [LoggerMessage(LogLevel.Error, "Failed job {JobId} of type {JobType}: no active host advertises the type and the stored job was last updated {Age} ago")]
    public static partial void FailingUnresolvableJob(this ILogger<JobsManager> logger, JobId jobId, JobType jobType, TimeSpan age);

    [LoggerMessage(LogLevel.Warning, "Unable to get job grain {JobId} for job type {JobType}. Error {Error}")]
    public static partial void UnableToGetJob(this ILogger<JobsManager> logger, JobId jobId, JobType jobType, IJobTypes.GetClrTypeForError error);

    [LoggerMessage(LogLevel.Warning, "Unable to get all jobs. Encountered error")]
    public static partial void UnableToGetAllJobs(this ILogger<JobsManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Failed to stop Job {JobId}")]
    public static partial void FailedToStopJob(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Failed to delete Job {JobId}")]
    public static partial void FailedToDeleteJob(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Could not resume Job {JobId} because it is not prepared yet")]
    public static partial void CannotResumeUnpreparedJob(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Job {JobId} cannot be resumed")]
    public static partial void JobCannotBeResumed(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Information, "Job {JobId} was not admitted to run and is not resumed")]
    public static partial void JobNotAdmitted(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Failed to resume Job {JobId}")]
    public static partial void FailedResumingJob(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Information, "Cleaning up dead jobs")]
    public static partial void CleaningUpDeadJobs(this ILogger<JobsManager> logger);

    [LoggerMessage(LogLevel.Information, "Found {Count} dead jobs to clean up")]
    public static partial void FoundDeadJobs(this ILogger<JobsManager> logger, int count);

    [LoggerMessage(LogLevel.Debug, "No dead jobs found")]
    public static partial void NoDeadJobsFound(this ILogger<JobsManager> logger);

    [LoggerMessage(LogLevel.Warning, "Failed to get jobs for cleanup")]
    public static partial void FailedToGetJobsForCleanup(this ILogger<JobsManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Information, "Found {Count} jobs left starting their steps with every step already completed")]
    public static partial void FoundStartingJobsWithAllStepsCompleted(this ILogger<JobsManager> logger, int count);

    [LoggerMessage(LogLevel.Information, "Found {Count} terminal jobs to clean up")]
    public static partial void FoundTerminalJobs(this ILogger<JobsManager> logger, int count);

    [LoggerMessage(LogLevel.Warning, "Failed to remove steps for terminal job {JobId}")]
    public static partial void FailedToRemoveTerminalJobSteps(this ILogger<JobsManager> logger, JobId jobId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Failed to remove the step success evidence of terminal job {JobId}")]
    public static partial void FailedToRemoveTerminalJobStepEvidence(this ILogger<JobsManager> logger, JobId jobId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Failed to remove the stored step plan of job {JobId}")]
    public static partial void FailedToRemoveStoredStepPlan(this ILogger<JobsManager> logger, JobId jobId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Failed to clean up orphaned step plans")]
    public static partial void FailedToCleanUpOrphanedStepPlans(this ILogger<JobsManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Failed to clean up orphaned job steps")]
    public static partial void FailedToCleanUpOrphanedSteps(this ILogger<JobsManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Failed to remove terminal job {JobId}")]
    public static partial void FailedToRemoveTerminalJob(this ILogger<JobsManager> logger, JobId jobId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "Terminal job retention is disabled because {Provider} does not support conditional execution removal")]
    public static partial void TerminalJobRemovalUnsupported(this ILogger<JobsManager> logger, string provider, Exception exception);

    [LoggerMessage(LogLevel.Debug, "Skipped removal because job {JobId} is no longer terminal")]
    public static partial void SkippedTerminalJobRemoval(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Failed to get step count for job {JobId}")]
    public static partial void FailedToGetStepCountForJob(this ILogger<JobsManager> logger, JobId jobId, Exception error);

    [LoggerMessage(LogLevel.Information, "Skipping job {JobId} due to step count retrieval error")]
    public static partial void SkippingJobDueToStepCountError(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Job {JobId} cannot be resumed because startup was interrupted without a saved step plan; replanning is unsafe")]
    internal static partial void CannotResumeJobWithoutStepPlan(this ILogger<JobsManager> logger, JobId jobId);

    [LoggerMessage(LogLevel.Warning, "Early grain deactivation notifications are unavailable; job rehydration will cancel on host shutdown or OnDeactivateAsync")]
    internal static partial void EarlyDeactivationNotificationsUnavailable(this ILogger<JobsManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Debug, "The jobs manager activation is already invalid; its rehydration keep-alive no longer needs releasing")]
    internal static partial void RehydrationKeepAliveAlreadyReleased(this ILogger<JobsManager> logger, Exception exception);

    [LoggerMessage(LogLevel.Information, "Jobs manager for scope '{Scope}' and namespace '{Namespace}' forwards to namespace '{CanonicalNamespace}', the spelling its storage holds it under")]
    internal static partial void ForwardingToCanonicalNamespace(this ILogger<JobsManager> logger, string scope, string @namespace, string canonicalNamespace);
}

public static class JobsManagerScopes
{
    public static IDisposable? BeginJobsManagerScope(this ILogger<JobsManager> logger, JobsManagerKey key) =>
        logger.BeginScope(new
        {
            key.Scope,
            key.Namespace
        });
}
