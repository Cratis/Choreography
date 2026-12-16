// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    /// <summary>
    /// Gets whether the current execution carries durable step success evidence.
    /// </summary>
    /// <remarks>
    /// An execution is new, and fails closed, only when its plan was recorded for that execution. Every other execution -
    /// one begun before the plan was recorded, by an older release, or on storage that keeps no evidence - keeps
    /// the legacy inference from the absence of step rows.
    /// </remarks>
    bool HasSuccessEvidence =>
        Storage.StepEvidence is not null &&
        State.ExecutionId is { } executionId &&
        State.SuccessEvidenceExecutionId == executionId &&
        State.PlannedSteps is not null;

    /// <summary>
    /// Records the planned steps of the current execution, once, so completion can be proven and not inferred.
    /// </summary>
    /// <param name="steps">The planned steps with their stage.</param>
    /// <param name="stepTypes">The step interfaces of the plan, whose hosting silos must support the evidence.</param>
    /// <returns>Awaitable task.</returns>
    /// <remarks>
    /// Does nothing when the storage keeps no evidence, when a silo that hosts the job class does not write markers, or
    /// when the plan is already recorded for this execution.
    /// </remarks>
    async Task RecordSuccessEvidencePlan(IReadOnlyCollection<(JobStepId Id, JobStepStage Stage)> steps, IReadOnlyCollection<Type> stepTypes)
    {
        if (Storage.StepEvidence is not { } store || State.ExecutionId is not { } executionId || HasSuccessEvidence || !JobStepSuccessEvidenceIsSupportedByEverySilo(stepTypes))
        {
            return;
        }

        var recorded = await store.RecordPlan(JobId, executionId, steps);
        recorded.RethrowError();
        State.SuccessEvidenceExecutionId = executionId;
        State.PlannedSteps = steps.Count;
    }

    bool JobStepSuccessEvidenceIsSupportedByEverySilo(IReadOnlyCollection<Type> stepTypes)
    {
        var support = ServiceProvider.GetService<IJobStepSuccessEvidenceSupport>()
            ?? (ServiceProvider.GetService<IClusterManifestProvider>() is { } manifestProvider ? new ClusterManifestJobStepSuccessEvidenceSupport(manifestProvider, ServiceProvider) : null);
        return support?.IsSupportedByEverySilo(this.GetGrainId().Type, stepTypes) ?? false;
    }

    /// <summary>
    /// Decides whether the execution may finalize as a success, and gives up the evidence when it can no longer be kept.
    /// </summary>
    /// <returns>True when the success markers cover the recorded plan; false when finalization has to wait.</returns>
    /// <remarks>
    /// Waiting never hangs the execution: when a silo that cannot write markers has joined since the plan was recorded, the
    /// execution gives up its evidence with a warning and the next watchdog tick finalizes it by the legacy inference.
    /// </remarks>
    async Task<bool> SuccessEvidenceCoversThePlan()
    {
        var evidence = await ReadSuccessEvidence();
        if (evidence is not null && evidence.Sum(_ => _.Succeeded) >= State.PlannedSteps)
        {
            return true;
        }

        await GiveUpSuccessEvidenceWhenSupportWasLost();
        return false;
    }

    async Task GiveUpSuccessEvidenceWhenSupportWasLost()
    {
        if (await SuccessEvidenceIsStillSupported())
        {
            return;
        }

        _logger.GivingUpSuccessEvidenceBecauseSupportWasLost();
        State.SuccessEvidenceExecutionId = null;
        State.PlannedSteps = null;
        await WriteState();
    }

    async Task<bool> SuccessEvidenceIsStillSupported()
    {
        try
        {
            var plan = await LoadStepPlan();
            if (plan is null)
            {
                return JobStepSuccessEvidenceIsSupportedByEverySilo([]);
            }

            return JobStepSuccessEvidenceIsSupportedByEverySilo([.. plan.Select(step => (Type)step.Type).Distinct()]);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Reads the success evidence of the current execution.
    /// </summary>
    /// <returns>The counts per stage, or null when the read is uncertain.</returns>
    async Task<IReadOnlyList<JobStepEvidenceCount>?> ReadSuccessEvidence()
    {
        try
        {
            var read = await Storage.StepEvidence!.Count(JobId, State.ExecutionId!.Value);
            if (read.TryGetException(out var exception))
            {
                _logger.FailedReadingSuccessEvidence(exception);
                return null;
            }
            if (!read.TryGetResult(out var counts) || counts is null)
            {
                return null;
            }
            if (counts.Sum(_ => _.Planned) != State.PlannedSteps)
            {
                _logger.InconsistentSuccessEvidence(State.PlannedSteps!.Value);
                return null;
            }
            return counts;
        }
        catch (Exception exception)
        {
            _logger.FailedReadingSuccessEvidence(exception);
            return null;
        }
    }

    /// <summary>
    /// Sets the progress from the evidence and the rows left in storage, never from the absence of rows.
    /// </summary>
    /// <param name="evidence">The evidence counts.</param>
    /// <param name="rowsNotSucceeded">The number of rows in storage that are not a success.</param>
    /// <param name="failed">The number of failed rows.</param>
    /// <param name="unreachable">The number of unreachable rows.</param>
    void ApplySuccessEvidence(IReadOnlyList<JobStepEvidenceCount> evidence, int rowsNotSucceeded, int failed, int unreachable)
    {
        var planned = State.PlannedSteps!.Value;
        State.Progress.TotalSteps = planned;
        State.Progress.FailedSteps = failed;
        State.Progress.UnreachableSteps = unreachable;
        State.Progress.SuccessfulSteps = Math.Max(0, Math.Min(evidence.Sum(_ => _.Succeeded), planned - rowsNotSucceeded));
    }
}
