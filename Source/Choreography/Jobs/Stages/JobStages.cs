// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.Stages;

/// <summary>
/// Computes the stages of a job from its steps.
/// </summary>
public static class JobStages
{
    /// <summary>
    /// Plan the stages for the steps of a job.
    /// </summary>
    /// <param name="stages">The <see cref="JobStepStage"/> of every step in the job.</param>
    /// <returns>The <see cref="JobStageProgress"/> for each stage, in the order they run - empty when every step is in the same stage.</returns>
    /// <remarks>
    /// A single stage has nothing to order, so it is not recorded - the job runs exactly as a job that never used
    /// stages does.
    /// </remarks>
    public static IList<JobStageProgress> Plan(IEnumerable<JobStepStage> stages)
    {
        var planned = stages
            .GroupBy(_ => _.Value)
            .OrderBy(_ => _.Key)
            .Select(_ => new JobStageProgress { Stage = _.Key, TotalSteps = _.Count() })
            .ToList();
        return planned.Count > 1 ? planned : [];
    }

    /// <summary>
    /// Rebuild the progress of each stage from the persisted state of the job's steps.
    /// </summary>
    /// <param name="steps">The persisted <see cref="JobStepState"/> of every step in the job.</param>
    /// <returns>The <see cref="JobStageProgress"/> for each stage, in the order they run - empty when every step is in the same stage.</returns>
    /// <remarks>
    /// Stage progress is counted as outcomes are reported, so an outcome that never reached storage leaves a stage
    /// short of its total forever. The steps are the record of what happened, which is what this counts from.
    /// </remarks>
    public static IList<JobStageProgress> Reconcile(IEnumerable<JobStepState> steps) => Reconcile(steps, []);

    /// <summary>
    /// Get the stage that is currently running - the first one that has not completed.
    /// </summary>
    /// <param name="stages">The stages of the job, in the order they run.</param>
    /// <returns>The current <see cref="JobStageProgress"/>, or null when every stage has completed.</returns>
    public static JobStageProgress? Current(this IEnumerable<JobStageProgress> stages) =>
        stages.FirstOrDefault(_ => !_.IsCompleted);

    /// <summary>
    /// Get the completed stage whose failures stop the job, if any.
    /// </summary>
    /// <param name="stages">The stages of the job, in the order they run.</param>
    /// <param name="behaviorFor">Resolves the <see cref="JobStageFailureBehavior"/> for a stage.</param>
    /// <returns>The <see cref="JobStageProgress"/> that stopped the job, or null when nothing has.</returns>
    public static JobStageProgress? StoppedBy(this IEnumerable<JobStageProgress> stages, Func<JobStepStage, JobStageFailureBehavior> behaviorFor) =>
        stages
            .TakeWhile(_ => _.IsCompleted)
            .FirstOrDefault(_ => _.HasFailures && behaviorFor(_.Stage) is JobStageFailureBehavior.StopJob);

    /// <summary>
    /// Rebuild the progress of each stage from the persisted state of the job's steps, keeping the stages a job had
    /// planned that no step record is left of.
    /// </summary>
    /// <param name="steps">The persisted <see cref="JobStepState"/> of every step in the job.</param>
    /// <param name="planned">The <see cref="JobStageProgress"/> the job had before it was rebuilt.</param>
    /// <returns>The <see cref="JobStageProgress"/> for each stage, in the order they run - empty when every step is in the same stage.</returns>
    /// <remarks>
    /// Persisting a success removes the step's record, so a stage whose steps all succeeded leaves nothing behind. It
    /// still ran: without it a job could look as if it had one stage left, and the stage after it would never start.
    /// </remarks>
    internal static IList<JobStageProgress> Reconcile(IEnumerable<JobStepState> steps, IEnumerable<JobStageProgress> planned)
    {
        var fromSteps = steps
            .GroupBy(_ => _.Stage.Value)
            .Select(_ => new JobStageProgress
            {
                Stage = _.Key,
                IsStarted = _.Any(step => step.Status is not JobStepStatus.Unknown),
                TotalSteps = _.Count(),
                SuccessfulSteps = _.Count(step => step.Status.IsSuccessful()),
                FailedSteps = _.Count(step => step.Status.IsFailed()),
                UnreachableSteps = _.Count(step => step.Status is JobStepStatus.Unreachable)
            })
            .ToList();
        var reconciled = fromSteps
            .Concat(planned
                .Where(stage => fromSteps.TrueForAll(_ => _.Stage != stage.Stage))
                .Select(stage => new JobStageProgress { Stage = stage.Stage, IsStarted = true }))
            .OrderBy(_ => _.Stage.Value)
            .ToList();
        return reconciled.Count > 1 ? reconciled : [];
    }

    /// <summary>
    /// Rebuild the progress of each stage from the persisted steps and the durable success evidence of the execution.
    /// </summary>
    /// <param name="steps">The persisted <see cref="JobStepState"/> of every step still in storage.</param>
    /// <param name="planned">The <see cref="JobStageProgress"/> the job had before it was rebuilt.</param>
    /// <param name="evidence">The planned and succeeded counts per stage.</param>
    /// <returns>The <see cref="JobStageProgress"/> for each stage, in the order they run - empty when every step is in the same stage.</returns>
    /// <remarks>
    /// A stage with no rows left is completed only when its success markers cover every step planned in it.
    /// </remarks>
    internal static IList<JobStageProgress> Reconcile(IEnumerable<JobStepState> steps, IEnumerable<JobStageProgress> planned, IReadOnlyList<JobStepEvidenceCount> evidence)
    {
        var rows = steps.ToList();
        var previous = planned.ToList();
        var reconciled = evidence
            .OrderBy(_ => _.Stage.Value)
            .Select(counts =>
            {
                var stageRows = rows.Where(step => step.Stage == counts.Stage).ToList();
                var notSucceeded = stageRows.Count(step => !step.Status.IsSuccessful());
                return new JobStageProgress
                {
                    Stage = counts.Stage,
                    IsStarted = stageRows.Exists(step => step.Status is not JobStepStatus.Unknown) || counts.Succeeded > 0 || previous.Exists(stage => stage.Stage == counts.Stage && stage.IsStarted),
                    TotalSteps = counts.Planned,
                    SuccessfulSteps = Math.Max(0, Math.Min(counts.Succeeded, counts.Planned - notSucceeded)),
                    FailedSteps = stageRows.Count(step => step.Status.IsFailed()),
                    UnreachableSteps = stageRows.Count(step => step.Status is JobStepStatus.Unreachable)
                };
            })
            .ToList();
        return reconciled.Count > 1 ? reconciled : [];
    }

    static bool IsSuccessful(this JobStepStatus status) => status is JobStepStatus.CompletedSuccessfully;

    static bool IsFailed(this JobStepStatus status) => status is JobStepStatus.CompletedWithFailure or JobStepStatus.Failed;
}
