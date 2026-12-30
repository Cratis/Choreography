// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Orleans.CodeGeneration;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Represents a job that typically runs as long-running with <see cref="IJobStep{TRequest, TResult, TState}"/>.
/// </summary>
[Version(3)]
public interface IJob : IGrainWithGuidCompoundKey
{
    /// <summary>
    /// Stop a running job.
    /// <remarks>
    /// Stop is different from Remove in that a stopped Job can be Resumed while a Removed Job cannot.
    /// A failed Job stays failed: its remaining steps are stopped, and it answers <see cref="StopJobError.JobIsNotRunning"/>
    /// once none of them runs, or <see cref="StopJobError.Unknown"/> while one still may.
    /// </remarks>
    /// </summary>
    /// <returns>Awaitable task.</returns>
    Task<Result<StopJobError>> Stop();

    /// <summary>
    /// Resume a job, either its paused, stopped or didn't get to finish before the host stopped.
    /// </summary>
    /// <returns>Awaitable task.</returns>
    /// <remarks>
    /// A persisted running status does not prove live work. Unfinished prepared steps are checked and restarted
    /// if their activation lost its performer; live steps are not restarted. Interrupted preparation fails explicitly.
    /// </remarks>
    Task<Result<ResumeJobSuccess, ResumeJobError>> Resume();

    /// <summary>
    /// Resume a job only when its stored status is <see cref="JobStatus.Running"/>.
    /// </summary>
    /// <returns>Awaitable task.</returns>
    /// <remarks>
    /// The status is checked in the job's own turn, so a stop or removal is serialized before or after the whole call
    /// and can never land between the check and the resume. A job in any other status is left untouched and
    /// <see cref="ResumeJobSuccess.JobIsNotRunning"/> is returned. For a running job it behaves exactly like <see cref="Resume"/>,
    /// which stays unrestricted.
    /// </remarks>
    Task<Result<ResumeJobSuccess, ResumeJobError>> ResumeIfRunning();

    /// <summary>
    /// Run a failed job again under its identity, with the request it was started with, when no step of it ever ran.
    /// </summary>
    /// <returns>The outcome of the new start, or the reason the job cannot be restarted.</returns>
    /// <remarks>
    /// Only a job that failed before its steps started qualifies, for instance because the start could not be persisted or
    /// its steps could not all be prepared. A job that failed after its steps started, or any of whose steps has run or
    /// recorded progress, answers <see cref="StartJobError.StepsMayHaveRun"/>, because running it again could repeat a step's
    /// work. A job that is not failed answers <see cref="StartJobError.NotFailed"/>. Steps that were prepared but never
    /// started are discarded.
    /// </remarks>
    Task<Result<StartJobError>> Restart();

    /// <summary>
    /// Continues a failed job from its prepared checkpoint without replacing its execution or repeating completed steps.
    /// </summary>
    /// <returns>The recovery outcome, or a refusal if the failed execution cannot be reopened.</returns>
    /// <remarks>
    /// Lost replies from <see cref="IJobStep.Start"/> or <see cref="IJobStep.Retry"/> are not reconciled beyond existing recovery.
    /// Call this method only after every silo is running a version that supports it.
    /// </remarks>
    Task<Result<ResumeJobSuccess, ResumeJobError>> ResumeFailed();

    /// <summary>
    /// Removed a running job.
    /// Remove is different from Stop in that a removed Job cannot be Resumed while a Stopped Job can.
    /// </summary>
    /// <returns>Awaitable task.</returns>
    Task<Result<RemoveJobError>> Remove();

    /// <summary>
    /// Run the steps of a job that completed with failures again, as a later attempt each.
    /// </summary>
    /// <returns>The number of steps that were run again, or the reason the job did not.</returns>
    /// <remarks>
    /// Opt-in per job type through <c language="csharp">Job.CanRetryFailedSteps</c>. It never changes what resuming does.
    /// </remarks>
    Task<Result<int, RetryFailedStepsError>> RetryFailed();

    /// <summary>
    /// Report a successful completion of a job step.
    /// </summary>
    /// <param name="stepId">The <see cref="JobStepId"/> of the step that was completed.</param>
    /// <param name="result">The <see cref="JobStepResult"/> for the succeeded step.</param>
    /// <returns>Awaitable task.</returns>
    Task<Result<JobError>> OnStepSucceeded(JobStepId stepId, JobStepResult result);

    /// <summary>
    /// Report that a job step has been stopped.
    /// </summary>
    /// <remarks>
    /// This is different from succeeded and failed in that this signifies that a job step has been manually stopped or paused.
    /// </remarks>
    /// <param name="stepId">The <see cref="JobStepId"/> of the step that was stopped.</param>
    /// <param name="jobStepResult">The <see cref="JobStepResult"/> for the stopped step.</param>
    /// <returns>Awaitable task.</returns>
    Task<Result<JobError>> OnStepStopped(JobStepId stepId, JobStepResult jobStepResult);

    /// <summary>
    /// Report failure of a job step.
    /// </summary>
    /// <param name="stepId">The <see cref="JobStepId"/> of the step that failed.</param>
    /// <param name="jobStepResult">The <see cref="JobStepResult"/> for the failed step.</param>
    /// <returns>Awaitable task.</returns>
    Task<Result<JobError>> OnStepFailed(JobStepId stepId, JobStepResult jobStepResult);
}

/// <summary>
/// Represents a job that typically runs as long-running with <see cref="IJobStep{TRequest, TResult, TState}"/>.
/// </summary>
/// <typeparam name="TRequest">Type of request object that gets passed to job.</typeparam>
public interface IJob<in TRequest> : IJob
    where TRequest : class, IJobRequest
{
    /// <summary>
    /// Start the job.
    /// </summary>
    /// <remarks>
    /// This is different from Resume in that it will prepare job steps before starting them and therefore is a method that cannot be called again after the job steps has been prepared.
    /// </remarks>
    /// <param name="request">The request object for the job.</param>
    /// <returns>Awaitable task.</returns>
    Task<Result<StartJobError>> Start(TRequest request);
}
