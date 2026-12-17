// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.Stages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Cratis.Choreography.Jobs;

public abstract partial class Job<TRequest, TJobState>
{
    readonly HashSet<JobStepId> _started = [];
    readonly HashSet<JobStepId> _inFlight = [];
    readonly HashSet<JobStepId> _settledInStorage = [];
    StepWindow? _stepWindow;

    /// <summary>
    /// Gets the maximum number of steps the job keeps active at once, or null to start every step up front.
    /// </summary>
    /// <remarks>
    /// Defaults to <see cref="JobsOptions.MaxActiveStepsPerJob"/>. A job with thousands of steps overrides this to
    /// keep its window as wide as whatever its steps call into can serve. Values below 1 are treated as 1.
    /// </remarks>
    protected virtual int? MaxActiveSteps => ServiceProvider.GetService<IOptions<JobsOptions>>()?.Value?.MaxActiveStepsPerJob;

    int? EffectiveMaxActiveSteps => MaxActiveSteps is { } max ? Math.Max(1, max) : null;

    bool CanFillWindow => EffectiveMaxActiveSteps is not null && !State.DrainPending && State.Status is JobStatus.Running or JobStatus.StartingSteps;

    /// <summary>
    /// Picks the steps that may be started now: the ones already started or found running in storage, and as many of
    /// the rest as the window has room for.
    /// </summary>
    /// <param name="candidates">The steps that are due to start.</param>
    /// <returns>The steps to start, marked as started.</returns>
    Dictionary<JobStepId, IJobStep> SelectWindow(Dictionary<JobStepId, IJobStep> candidates)
    {
        if (EffectiveMaxActiveSteps is not { } max)
        {
            _stepWindow = null;
            _started.UnionWith(candidates.Keys);
            return candidates;
        }

        var room = max - WindowForCurrentStage().Active.Count;
        candidates = candidates
            .Where(candidate => !_settledInStorage.Contains(candidate.Key))
            .ToDictionary(candidate => candidate.Key, candidate => candidate.Value);
        var selected = candidates
            .Where(candidate => HoldsWindowPlace(candidate.Key))
            .ToDictionary(candidate => candidate.Key, candidate => candidate.Value);
        foreach (var candidate in candidates.Where(candidate => !selected.ContainsKey(candidate.Key)))
        {
            if (room-- <= 0)
            {
                break;
            }
            selected[candidate.Key] = candidate.Value;
        }

        foreach (var stepId in selected.Keys)
        {
            ReserveWindowPlace(stepId);
        }
        return selected;
    }

    bool HoldsWindowPlace(JobStepId stepId) => _started.Contains(stepId) || _inFlight.Contains(stepId);

    void ReserveWindowPlace(JobStepId stepId)
    {
        _started.Add(stepId);
        if (_jobStepGrains?.ContainsKey(stepId) == true)
        {
            _stepWindow?.Active.Add(stepId);
        }
    }

    void RemoveTrackedStep(JobStepId stepId)
    {
        _jobStepGrains?.Remove(stepId);
        _stepWindow?.Active.Remove(stepId);
    }

    /// <summary>
    /// Forgets that a step holds a place in the window.
    /// </summary>
    /// <param name="stepId">The <see cref="JobStepId"/> of the step.</param>
    void LeaveWindow(JobStepId stepId)
    {
        _stepWindow?.Active.Remove(stepId);
        _started.Remove(stepId);
        _inFlight.Remove(stepId);
        _settledInStorage.Remove(stepId);
    }

    void ClearTrackedSteps()
    {
        _jobStepGrains?.Clear();
        _stepWindow = null;
    }

    void ResetWindow()
    {
        _stepWindow = null;
        _started.Clear();
        _inFlight.Clear();
        _settledInStorage.Clear();
    }

    StepWindow WindowForCurrentStage()
    {
        var isStaged = IsStaged;
        var currentStage = isStaged ? State.Progress.Stages.Current()?.Stage : null;
        var scope = new WindowScope(_jobStepGrains, currentStage, isStaged);
        return _stepWindow is { } window && window.Scope == scope ? window : _stepWindow = BuildWindow(scope);
    }

    StepWindow BuildWindow(WindowScope scope)
    {
        var window = new StepWindow(scope);
        if (scope.Tracked is not { } tracked)
        {
            return window;
        }

        // Keep the tracked order and count active steps across all stages, including the last step of the
        // previous stage until its outcome handler untracks it.
        foreach (var stepId in tracked.Keys)
        {
            if (HoldsWindowPlace(stepId))
            {
                if (!_settledInStorage.Contains(stepId))
                {
                    window.Active.Add(stepId);
                }
            }
            else if (!_pendingRetries.ContainsKey(stepId) && IsInWindowStage(stepId, scope.Stage, scope.IsStaged))
            {
                window.Waiting.Enqueue(stepId);
            }
        }
        return window;
    }

    bool IsInWindowStage(JobStepId stepId, JobStepStage? currentStage, bool isStaged) =>
        !isStaged || (_jobStepStages.TryGetValue(stepId, out var stage) && stage == currentStage);

    bool IsWaiting(JobStepId stepId) => !HoldsWindowPlace(stepId) && !_pendingRetries.ContainsKey(stepId);

    Dictionary<JobStepId, IJobStep>? TakeWaitingSteps(int max)
    {
        var window = WindowForCurrentStage();
        Dictionary<JobStepId, IJobStep>? selected = null;
        while (window.Active.Count < max && window.Waiting.TryDequeue(out var stepId))
        {
            // A queued step may have been restarted separately or reported an outcome before its turn.
            if (_jobStepGrains?.TryGetValue(stepId, out var grain) == true && IsWaiting(stepId))
            {
                ReserveWindowPlace(stepId);
                (selected ??= []).Add(stepId, grain);
            }
        }
        return selected;
    }

    /// <summary>
    /// Starts the next steps of the current stage while the window has room.
    /// </summary>
    /// <returns>A task representing the operation.</returns>
    async Task FillWindow()
    {
        if (!_resumeHookOwed)
        {
            await FillWindowOfAnActivationThatMayDispatch();
        }
    }

    async Task FillWindowOfAnActivationThatMayDispatch()
    {
        if (!CanFillWindow)
        {
            return;
        }

        try
        {
            while (true)
            {
                var window = TakeWaitingSteps(EffectiveMaxActiveSteps ?? int.MaxValue);
                if (window is null)
                {
                    return;
                }

                _logger.FillingWindow(window.Count);
                var started = await StartAndSubscribeToJobSteps(this.GetGrainId(), window);
                if (started.IsSuccess)
                {
                    return;
                }

                // Steps that could not start were recorded and counted as failed, which frees their place and may complete a stage or the job.
                foreach (var stepId in window.Keys)
                {
                    await AdvanceStagesAfter(stepId);
                }
                _ = await HandleCompletionResult(await HandleCompletion());
            }
        }
        catch (Exception ex)
        {
            _logger.FailedFillingWindow(ex);
        }
    }

    /// <summary>
    /// Counts the steps that were never started as stopped, since they will never report that they stopped.
    /// </summary>
    /// <returns>A task representing the operation.</returns>
    /// <remarks>
    /// Only a job with a window has such steps. They stay prepared in storage and start again when the job resumes.
    /// </remarks>
    async Task AccountForStepsThatNeverStarted()
    {
        await FlushPendingRetriesAsFailures();
        if (EffectiveMaxActiveSteps is null)
        {
            return;
        }

        var neverStarted = StepsInCurrentStage()
            .Where(step => !HoldsWindowPlace(step.Key))
            .Select(step => step.Key)
            .ToList();
        foreach (var stepId in neverStarted)
        {
            _ = CountStop(stepId);
        }

        // The next execution begins with an empty window.
        ResetWindow();
    }

    readonly record struct WindowScope(Dictionary<JobStepId, IJobStep>? Tracked, JobStepStage? Stage, bool IsStaged);

    sealed class StepWindow(WindowScope scope)
    {
        public WindowScope Scope { get; } = scope;

        public Queue<JobStepId> Waiting { get; } = new();

        public HashSet<JobStepId> Active { get; } = [];
    }
}
