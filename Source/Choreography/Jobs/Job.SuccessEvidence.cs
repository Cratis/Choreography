// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    /// <summary>
    /// Whether the finalization in progress infers success from the absence of step rows, because a silo that writes no markers was positively found.
    /// </summary>
    bool _inferSuccessFromAbsence;

    /// <summary>
    /// Gets whether the current execution requires durable step success evidence.
    /// </summary>
    /// <remarks>
    /// An execution is new, and fails closed, only when its plan was recorded for that execution. Every other execution -
    /// one begun before the plan was recorded, by an older release, or on storage that keeps no evidence - keeps
    /// the legacy inference from the absence of step rows. Once enrolled, the execution stays enrolled even if the
    /// evidence storage or the silos that write markers become unavailable.
    /// </remarks>
    bool HasSuccessEvidence =>
        State.ExecutionId is { } executionId &&
        State.SuccessEvidenceExecutionId == executionId &&
        State.PlannedSteps is not null;

    /// <summary>
    /// Gets whether the current finalization requires durable step success evidence.
    /// </summary>
    bool UsesSuccessEvidence => HasSuccessEvidence && !_inferSuccessFromAbsence;

    /// <summary>
    /// Gets whether a silo hosting the job was positively found not to write step success markers.
    /// </summary>
    /// <remarks>
    /// Such a silo can delete the row of a step that succeeded without a marker, so the evidence can never cover that step.
    /// An unknown capability proves nothing and keeps deferring.
    /// </remarks>
    /// <returns>True when an older silo was confirmed.</returns>
    bool OlderSiloConfirmed()
    {
        var support = ServiceProvider.GetService<IJobStepSuccessEvidenceSupport>()
            ?? (ServiceProvider.GetService<IClusterManifestProvider>() is { } manifestProvider ? new ClusterManifestJobStepSuccessEvidenceSupport(manifestProvider, ServiceProvider) : null);
        return support?.GetSupport(this.GetGrainId().Type, []) is JobStepSuccessEvidenceSupportState.Unsupported;
    }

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
    /// Decides whether the execution may finalize as a success.
    /// </summary>
    /// <returns>True when the success markers cover the recorded plan; false when finalization has to wait.</returns>
    async Task<bool> SuccessEvidenceCoversThePlan() =>
        await ReadSuccessEvidence() is { } evidence && evidence.Sum(_ => _.Succeeded) >= State.PlannedSteps;

    /// <summary>
    /// Reads the success evidence of the current execution.
    /// </summary>
    /// <returns>The counts per stage, or null when the read is uncertain.</returns>
    async Task<IReadOnlyList<JobStepEvidenceCount>?> ReadSuccessEvidence()
    {
        if (Storage.StepEvidence is not { } store)
        {
            return null;
        }

        try
        {
            var read = await store.Count(JobId, State.ExecutionId!.Value);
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
