// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_a_dispatch_reply_is_lost.given;

/// <summary>
/// A running job with two steps and a window of one, whose steps are retried up to three times without a backoff.
/// </summary>
public class a_job_with_a_window_of_one : for_Job.given.a_running_job_with_steps
{
    protected override int NumberOfSteps => 2;

    protected override int? Window => 1;

    protected override JobsOptions CreateOptions() => new() { MaxStepAttempts = 3, StepRetryBackoff = TimeSpan.Zero };

    protected int RetriesOf(int index, int attempt) =>
        _steps[index].Invocations.Count(_ => _.Method.Name == nameof(IJobStep.Retry) && _.Arguments[1] is int retried && retried == attempt);

    /// <summary>
    /// Makes the first retry of an attempt throw, as when the reply to it is lost, and later ones answer as given.
    /// </summary>
    /// <param name="index">The index of the step.</param>
    /// <param name="attempt">The attempt.</param>
    /// <param name="thenAnswer">What a retry of the same attempt answers afterwards.</param>
    protected void LoseTheReplyOfRetry(int index, int attempt, Result<StartJobStepError> thenAnswer) =>
        _steps[index].SetupSequence(_ => _.Retry(It.IsAny<GrainId>(), attempt))
            .ThrowsAsync(new TimeoutException("The reply was lost"))
            .ReturnsAsync(thenAnswer);

    /// <summary>
    /// Stores the failure of an attempt of a step as the step persists it before it reports it.
    /// </summary>
    /// <param name="index">The index of the step.</param>
    /// <param name="attempt">The attempt that failed.</param>
    protected void StoreTheFailureOf(int index, int attempt)
    {
        var stored = StoredJobStep(_stepIds[index]);
        stored.Status = JobStepStatus.CompletedWithFailure;
        stored.Attempt = attempt;
        stored.ExecutionStamp = _job.CurrentState.ExecutionId;
        stored.StatusChanges = [new JobStepStatusChanged { Status = JobStepStatus.CompletedWithFailure, ExceptionMessages = ["failed"] }];
    }

    void Establish() => ReadAnswersFromStoredSteps();
}
