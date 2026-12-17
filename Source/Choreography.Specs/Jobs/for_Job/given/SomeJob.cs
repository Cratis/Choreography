// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Jobs.Stages;

namespace Cratis.Choreography.Jobs.for_Job.given;

public class SomeJob : Job<SomeRequest, SomeJobState>, IGrainType
{
    public List<JobStepDetails> StepsToPrepare = [];
    public bool OnCompletedThrows;
    public bool ShouldBeRemovedAfterCompleted;
    public bool ShouldBeRemovedAfterCompletedWithFailures;
    public bool ShouldBeResumable;
    public bool StartInBackground;

    protected override bool StartStepsInBackground => StartInBackground;
    public Func<Task>? BeforeStarting;
    public int BeforeStartingCount;
    public Func<JobStepDispatchContext, Task>? BeforeDispatching;
    public List<JobStepDispatchContext> DispatchContexts = [];
    public Func<SomeJobState, bool>? RejectWrite;
    public Func<Task<IImmutableList<JobStepDetails>>>? PlanSteps;
    public Func<Task>? AfterWrite;
    public Func<Task>? BeforeResuming;
    public int BeforeResumingCount;
    public HashSet<JobStepStage> StagesContinuingOnFailure = [];

    public int? Window;
    public Func<JobStepId, JobStepResult, int, bool>? RetryWhen;
    public bool RetryFailedStepsAllowed;
    public ISet<string>? ActiveSiloAddresses;

    public Type GrainType => typeof(ISomeJob);

    public SomeJobState CurrentState => State;

    public int PrepareStepsCount;
    SomeJobState? _durable;

    protected override Task<IImmutableList<JobStepDetails>> PrepareSteps(SomeRequest request)
    {
        PrepareStepsCount++;
        return PlanSteps?.Invoke() ?? Task.FromResult<IImmutableList<JobStepDetails>>(StepsToPrepare.ToImmutableList());
    }

    protected override bool KeepAfterCompleted => !ShouldBeRemovedAfterCompleted;
    protected override bool KeepAfterCompletedWithFailures => !ShouldBeRemovedAfterCompletedWithFailures;
    public int AllStepsCompletedCount;
    public int StoppedCount;
    public bool OnStoppedThrows;
    public bool FailClears;
    public int ClearAttempts;
    public bool FailWrites;
    public int WriteAttempts;
    public bool PersistBeforeFailingWrite;
    public List<SomeJobState> WrittenStates = [];
    public List<JobStepId> HandledStepResults = [];
    public int ResultsSeenAtCompletion;
    public int SuccessfulStepsAtCompletion;
    public int TotalStepsAtCompletion;
    public int StoppedStepsAtCompletion;
    public IList<JobStepId> CompletedStepsCountedAtCompletion = [];

    protected override Task OnStepCompletedOrStopped(JobStepId jobStepId, JobStepResult result)
    {
        HandledStepResults.Add(jobStepId);
        return Task.CompletedTask;
    }

    protected override Task OnAllStepsCompleted()
    {
        AllStepsCompletedCount++;
        ResultsSeenAtCompletion = HandledStepResults.Count;
        SuccessfulStepsAtCompletion = State.Progress.SuccessfulSteps;
        TotalStepsAtCompletion = State.Progress.TotalSteps;
        StoppedStepsAtCompletion = State.Progress.StoppedSteps;
        CompletedStepsCountedAtCompletion = State.CompletedStepsCounted;
        return OnCompletedThrows
            ? Task.FromException(new Exception())
            : Task.CompletedTask;
    }

    public TimeSpan DelayAfter(int failedAttempt) => GetStepRetryDelay(failedAttempt);

    protected override int? MaxActiveSteps => Window ?? base.MaxActiveSteps;

    protected override bool ShouldRetryStep(JobStepId stepId, JobStepResult result, int attempt) =>
        RetryWhen?.Invoke(stepId, result, attempt) ?? base.ShouldRetryStep(stepId, result, attempt);

    protected override bool CanRetryFailedSteps => RetryFailedStepsAllowed;

    protected override Task<ISet<string>?> GetActiveSilos() => Task.FromResult(ActiveSiloAddresses);

    protected override Task<bool> CanResume() => Task.FromResult(ShouldBeResumable);

    protected override Task OnBeforeStartingJobSteps()
    {
        BeforeStartingCount++;
        return BeforeStarting?.Invoke() ?? Task.CompletedTask;
    }

    protected override async Task OnBeforeDispatchingJobSteps(JobStepDispatchContext context)
    {
        if (BeforeDispatching is not null)
        {
            await BeforeDispatching(context);
        }
        DispatchContexts.Add(context);
    }

    protected override Task OnBeforeResumingJobSteps()
    {
        BeforeResumingCount++;
        return BeforeResuming?.Invoke() ?? Task.CompletedTask;
    }

    protected override Task OnStopped()
    {
        StoppedCount++;
        return OnStoppedThrows
            ? Task.FromException(new InvalidOperationException("The stopped hook failed"))
            : Task.CompletedTask;
    }

    protected override async Task WriteStateAsync()
    {
        WriteAttempts++;
        var rejected = FailWrites || RejectWrite?.Invoke(State) == true;
        if (!rejected || PersistBeforeFailingWrite)
        {
            await base.WriteStateAsync();
            var written = new SomeJobState
            {
                Id = State.Id,
                Type = State.Type,
                Request = State.Request,
                Status = State.Status,
                ExecutionId = State.ExecutionId,
                UsesStepDispatchJournal = State.UsesStepDispatchJournal,
                AppliedStepDispatches = State.AppliedStepDispatches.ToList(),
                StatusChanges = State.StatusChanges.ToList(),
                DrainPending = State.DrainPending,
                StopFinalized = State.StopFinalized,
                StoppedStepsCounted = State.StoppedStepsCounted.ToList(),
                CompletedStepsCounted = State.CompletedStepsCounted.ToList(),
                StepPlan = State.StepPlan?.ToList(),
                HasStoredStepPlan = State.HasStoredStepPlan,
                StoredStepPlanIncarnation = State.StoredStepPlanIncarnation,
                Progress = State.Progress with { Stages = State.Progress.Stages.Select(stage => stage with { }).ToList() }
            };
            WrittenStates.Add(written);
            _durable = written;
        }
        if (rejected)
        {
            throw new InvalidOperationException("The write failed");
        }
        if (AfterWrite is not null)
        {
            await AfterWrite();
        }
    }

    /// <summary>
    /// Reads what was last written, as a real storage would, instead of the in-memory state that a failed write may have undone.
    /// </summary>
    /// <returns>Awaitable task.</returns>
    protected override async Task ReadStateAsync()
    {
        await base.ReadStateAsync();
        if (_durable is null)
        {
            return;
        }

        State.Status = _durable.Status;
        State.StatusChanges = _durable.StatusChanges.ToList();
        State.DrainPending = _durable.DrainPending;
        State.StopFinalized = _durable.StopFinalized;
        State.StoppedStepsCounted = _durable.StoppedStepsCounted.ToList();
        State.CompletedStepsCounted = _durable.CompletedStepsCounted.ToList();
        State.StepPlan = _durable.StepPlan?.ToList();
        State.HasStoredStepPlan = _durable.HasStoredStepPlan;
        State.StoredStepPlanIncarnation = _durable.StoredStepPlanIncarnation;
        State.Progress = _durable.Progress with { Stages = _durable.Progress.Stages.Select(stage => stage with { }).ToList() };
    }

    protected override Task ClearStateAsync()
    {
        ClearAttempts++;
        return FailClears
            ? Task.FromException(new InvalidOperationException("The clear failed"))
            : base.ClearStateAsync();
    }

    protected override JobStageFailureBehavior GetFailureBehaviorFor(JobStepStage stage) =>
        StagesContinuingOnFailure.Contains(stage) ? JobStageFailureBehavior.ContinueWithNextStage : JobStageFailureBehavior.StopJob;
}