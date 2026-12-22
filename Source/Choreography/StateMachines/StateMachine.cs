// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Reflection;
using Cratis.Choreography.Actions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Orleans.Core;

namespace Cratis.Choreography.StateMachines;

/// <summary>
/// Represents a base implementation of <see cref="IStateMachine{TStoredState}"/>.
/// </summary>
/// <typeparam name="TStoredState">Type of stored state.</typeparam>
public abstract class StateMachine<TStoredState> : Grain<TStoredState>, IStateMachine<TStoredState>, IIdentifiable
{
    static readonly NoOpState<TStoredState> _noOpState = new();
    static readonly MethodInfo _canTransitionToMethod = typeof(IState<TStoredState>).GetMethod(nameof(IState<TStoredState>.CanTransitionTo))!;

    readonly bool _hasSuppliedStorage;
    readonly Queue<(Type TargetState, long AdmissionGeneration)> _scheduledTransitions = new();
    Dictionary<Type, IState<TStoredState>> _states = [];
    IState<TStoredState> _currentState = _noOpState;
    long _entryGeneration;
    bool _isLeaving;
    ILogger<StateMachine<TStoredState>>? _logger;
    GrainIdentity? _identity;
    StateMachineControl? _control;

    /// <summary>
    /// Initializes a new instance of the <see cref="StateMachine{TStoredState}"/> class, with the stored state
    /// coming from the grain storage configured for the grain, typically through a
    /// <see cref="global::Orleans.Providers.StorageProviderAttribute"/>.
    /// </summary>
    protected StateMachine()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="StateMachine{TStoredState}"/> class, with the stored state
    /// coming from the supplied <see cref="IStorage{TStoredState}"/> rather than a configured grain storage provider.
    /// </summary>
    /// <param name="storage">The <see cref="IStorage{TStoredState}"/> holding the stored state.</param>
    /// <remarks>
    /// Orleans does not read supplied storage as part of the grain lifecycle, so the state machine reads it on
    /// activation, before <see cref="OnActivation"/> is called and the current state is resolved.
    /// </remarks>
    protected StateMachine(IStorage<TStoredState> storage)
        : base(storage)
    {
        _hasSuppliedStorage = true;
    }

    /// <summary>
    /// Gets whether or not the state machine is in a state.
    /// </summary>
    public bool IsInActiveState => _currentState.GetType() != _noOpState.GetType();

    /// <inheritdoc/>
    public GrainIdentity Identity => _identity ??= GrainIdentity.Of(this, GrainKind.StateMachine);

    /// <summary>
    /// Gets the initial state of the state machine.
    /// </summary>
    /// <returns>Type of initial state.</returns>
    protected virtual Type InitialState => typeof(NoOpState<TStoredState>);

    /// <summary>
    /// Gets whether the current state is waiting to run its entry actions.
    /// </summary>
    protected bool IsAwaitingEntry { get; private set; }

    /// <summary>
    /// Gets whether a transition, or one requested while it ran, is still running.
    /// </summary>
    protected bool IsTransitioning { get; private set; }

    /// <summary>
    /// Gets the deduplication key for the current entry actions, or null when no key is available.
    /// </summary>
    protected virtual string? EntryKey => null;

    /// <inheritdoc/>
    public override async Task OnActivateAsync(CancellationToken cancellationToken)
    {
        _logger = ServiceProvider.GetService<ILogger<StateMachine<TStoredState>>>() ?? NullLogger<StateMachine<TStoredState>>.Instance;

        if (_hasSuppliedStorage)
        {
            await ReadStateAsync();
        }

        await OnActivation(cancellationToken);
        _states = CreateStates().ToDictionary(_ => _.GetType());
        _states[typeof(NoOpState<TStoredState>)] = new NoOpState<TStoredState>();
        foreach (var state in _states.Values.OfType<State<TStoredState>>())
        {
            state.StateMachine = this;
        }

        await EnterResolvedState(cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task OnDeactivateAsync(DeactivationReason reason, CancellationToken cancellationToken)
    {
        State = await _currentState.OnLeave(State);
        await WriteStateAsync();
    }

    /// <inheritdoc/>
    public Task<IState<TStoredState>> GetCurrentState() => Task.FromResult(_currentState);

    /// <inheritdoc/>
    public Task<bool> CanTransitionTo<TState>()
        where TState : IState<TStoredState> => _currentState.CanTransitionTo<TState>(State);

    /// <inheritdoc/>
    /// <remarks>
    /// A transition the current state refuses does nothing and completes without an error; it is not a failure. Call
    /// <see cref="CanTransitionTo{TState}"/> first when the caller needs to branch on whether it is allowed.
    /// A request admitted during an ongoing transition completes its task before it is executed. Queued targets
    /// run in FIFO order. If no state has been entered since a target's request-time guard began, its admission decision stands.
    /// Otherwise, it is checked against the state it would leave and silently skipped if refused. If the drain fails,
    /// pending requests are discarded and the task owning the drain observes the failure.
    /// </remarks>
    public async Task TransitionTo<TState>()
        where TState : IState<TStoredState>
    {
        ThrowIfUnknownStateType(typeof(TState));
        var admissionGeneration = _entryGeneration;
        if (await CanTransitionTo<TState>())
        {
            await PerformTransition(typeof(TState), admissionGeneration);
        }
    }

    /// <inheritdoc/>
    public Task<IImmutableList<IState<TStoredState>>> GetStates() => Task.FromResult<IImmutableList<IState<TStoredState>>>(_states.Values.ToImmutableList());

    /// <summary>
    /// Gets the states for this state machine.
    /// </summary>
    /// <returns>A collection of states.</returns>
    public abstract IImmutableList<IState<TStoredState>> CreateStates();

    /// <summary>
    /// Called when the state machine is activating.
    /// </summary>
    /// <param name="cancellationToken"><see cref="CancellationToken"/> for any cancellations.</param>
    /// <returns>Awaitable task.</returns>
    public virtual Task OnActivation(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Transition to a state by type, if the current state allows it.
    /// </summary>
    /// <param name="stateType">The type of state to transition to.</param>
    /// <returns>True if the transition was admitted, false if the current state refused it.</returns>
    internal async Task<bool> TryTransitionTo(Type stateType)
    {
        ThrowIfNotAStateType(stateType);
        ThrowIfUnknownStateType(stateType);

        var admissionGeneration = _entryGeneration;
        if (!await CanTransitionTo(stateType))
        {
            return false;
        }

        await PerformTransition(stateType, admissionGeneration);
        return true;
    }

    /// <summary>
    /// Check if the current state allows a transition to a specific state, identified by its type.
    /// </summary>
    /// <param name="stateType">Type of state to check.</param>
    /// <returns>True if it can, false if not.</returns>
    /// <remarks>
    /// This asks the current state exactly as <see cref="CanTransitionTo{TState}"/> does, by calling
    /// <see cref="IState{TStoredState}.CanTransitionTo{TTargetState}(TStoredState)"/> with <paramref name="stateType"/>
    /// as the target state type. Use it when the target state is only known as a <see cref="Type"/>.
    /// </remarks>
    /// <exception cref="InvalidTypeForState">Thrown when <paramref name="stateType"/> is not a state for this state machine.</exception>
    protected Task<bool> CanTransitionTo(Type stateType)
    {
        ThrowIfNotAStateType(stateType);
        return (Task<bool>)_canTransitionToMethod
            .MakeGenericMethod(stateType)
            .Invoke(_currentState, BindingFlags.DoNotWrapExceptions, binder: null, [State], culture: null)!;
    }

    /// <summary>
    /// Transition to a specific state, identified by its type, if the current state allows it.
    /// </summary>
    /// <param name="stateType">Type of state to transition to.</param>
    /// <returns>Task representing the asynchronous operation.</returns>
    /// <remarks>
    /// This behaves exactly as <see cref="TransitionTo{TState}"/>: the transition only happens when the current state
    /// allows it, and a refused transition does nothing and completes without an error. Call
    /// <see cref="CanTransitionTo(Type)"/> first when the caller needs to branch on it. Requests admitted while entering a state complete their tasks on admission. Queued targets run in
    /// FIFO order. If no state has been entered since a target's request-time guard began, its admission decision stands. Otherwise,
    /// it is checked against the state it would leave and silently skipped if refused. A failed drain discards pending
    /// requests and reports the failure to its owner. Use it when the target state is only known as a <see cref="Type"/>.
    /// </remarks>
    /// <exception cref="InvalidTypeForState">Thrown when <paramref name="stateType"/> is not a state for this state machine.</exception>
    /// <exception cref="UnknownStateTypeInStateMachine">Thrown when <paramref name="stateType"/> is not one of the states of this state machine.</exception>
    protected async Task TransitionTo(Type stateType)
    {
        ThrowIfNotAStateType(stateType);
        ThrowIfUnknownStateType(stateType);
        await TryTransitionTo(stateType);
    }

    /// <summary>
    /// Resolve the state to enter when the state machine activates.
    /// </summary>
    /// <returns>Type of state to enter.</returns>
    /// <remarks>
    /// By default, this is the state recorded in <see cref="StateMachineState.CurrentState"/> when the stored state is a
    /// <see cref="StateMachineState"/> with a current state recorded, and <see cref="InitialState"/> otherwise. Override it
    /// to derive the state from somewhere else, such as an authoritative model held in the stored state. It is called
    /// after <see cref="OnActivation"/> and after the states have been created.
    /// </remarks>
    /// <exception cref="UnknownCurrentState">Thrown when the recorded current state is not one of the states of this state machine.</exception>
    protected virtual Type ResolveActivationState()
    {
        if (State is StateMachineState stateMachineState && !string.IsNullOrEmpty(stateMachineState.CurrentState))
        {
            var state = _states.Values.FirstOrDefault(_ => _.GetType().FullName == stateMachineState.CurrentState) ?? throw new UnknownCurrentState(stateMachineState.CurrentState, GetType());
            return state.GetType();
        }

        return InitialState;
    }

    /// <summary>
    /// Decides which actions to run when the machine enters its resolved state.
    /// </summary>
    /// <param name="stateType">The resolved state type.</param>
    /// <returns>Whether to resume, enter, or await entry.</returns>
    protected virtual Task<StateActivation> ResolveActivation(Type stateType) => Task.FromResult(
        State is StateMachineState { CurrentState.Length: > 0 } ? StateActivation.Resume : StateActivation.Enter);

    /// <summary>
    /// Checks whether the entry actions are due, before executing any of them.
    /// </summary>
    /// <param name="state">The state being entered.</param>
    /// <returns>True to execute the entry actions; otherwise, false.</returns>
    protected virtual Task<bool> ShouldExecuteEntryActions(IState<TStoredState> state) => Task.FromResult(true);

    /// <summary>
    /// Called after the entry actions have succeeded and before the running actions begin.
    /// </summary>
    /// <param name="state">The state that was entered.</param>
    /// <returns>Awaitable task.</returns>
    protected virtual Task OnEntered(IState<TStoredState> state) => Task.CompletedTask;

    /// <summary>
    /// Installs the resolved state and runs the actions selected by <see cref="ResolveActivation"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the transition.</param>
    /// <returns>Awaitable task.</returns>
    protected async Task EnterResolvedState(CancellationToken cancellationToken = default)
    {
        var activationState = ResolveActivationState();
        InvalidTypeForState.ThrowIfInvalid(activationState);
        ThrowIfUnknownStateType(activationState);
        await PerformTransition(activationState, _entryGeneration, await ResolveActivation(activationState), cancellationToken);
    }

    /// <summary>
    /// Installs a state without running any of its actions, leaving its entry waiting for <see cref="CompleteEntry"/>.
    /// </summary>
    /// <param name="stateType">The type of state to install.</param>
    /// <param name="cancellationToken">Cancellation token for the transition.</param>
    /// <returns>Awaitable task.</returns>
    /// <exception cref="UnknownStateTypeInStateMachine">Thrown when <paramref name="stateType"/> is not one of the states of this state machine.</exception>
    protected async Task AwaitEntryOf(Type stateType, CancellationToken cancellationToken = default)
    {
        ThrowIfUnknownStateType(stateType);
        await PerformTransition(stateType, _entryGeneration, StateActivation.Await, cancellationToken);
    }

    /// <summary>
    /// Completes a waiting entry and runs its running actions, then drains transitions requested by those actions.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the entry and any queued transitions.</param>
    /// <returns>Awaitable task.</returns>
    protected async Task CompleteEntry(CancellationToken cancellationToken = default)
    {
        if (!IsAwaitingEntry || IsTransitioning)
        {
            return;
        }

        await ExecuteAndDrain(EnterAndRun, cancellationToken);

        async Task EnterAndRun()
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await ShouldExecuteEntryActions(_currentState))
            {
                await ExecuteActions(_currentState, StateActionPhase.Entry, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                await OnEntered(_currentState);
            }

            IsAwaitingEntry = false;
            cancellationToken.ThrowIfCancellationRequested();
            await ExecuteActions(_currentState, StateActionPhase.Running, cancellationToken);
        }
    }

    /// <summary>
    /// Runs an admitted transition or a waiting entry, including any transitions its actions request.
    /// </summary>
    /// <param name="transition">The transition and its queued work to run once, awaiting its completion.</param>
    /// <returns>Awaitable task that propagates the transition's failure to its caller.</returns>
    protected virtual Task ExecuteTransition(Func<Task> transition) => transition();

    /// <summary>
    /// Method that gets called before entering a state.
    /// </summary>
    /// <param name="state">Instance of the state that will be entered.</param>
    /// <returns>Awaitable task.</returns>
    protected virtual Task OnBeforeEnteringState(IState<TStoredState> state) => Task.CompletedTask;

    /// <summary>
    /// Method that gets called after entering a state.
    /// </summary>
    /// <param name="state">Instance of the state that was entered.</param>
    /// <returns>Awaitable task.</returns>
    protected virtual Task OnAfterEnteringState(IState<TStoredState> state) => Task.CompletedTask;

    /// <summary>
    /// Method that gets called before leaving a state.
    /// </summary>
    /// <param name="state">Instance of the state that will be entered.</param>
    /// <returns>Awaitable task.</returns>
    protected virtual Task OnBeforeLeavingState(IState<TStoredState> state) => Task.CompletedTask;

    /// <summary>
    /// Method that gets called after leaving a state.
    /// </summary>
    /// <param name="state">Instance of the state that was entered.</param>
    /// <returns>Awaitable task.</returns>
    protected virtual Task OnAfterLeavingState(IState<TStoredState> state) => Task.CompletedTask;

    async Task PerformTransition(Type stateType, long admissionGeneration, StateActivation activation = StateActivation.Enter, CancellationToken cancellationToken = default)
    {
        _logger?.TransitioningTo(stateType);
        if (IsTransitioning)
        {
            if (_isLeaving)
            {
                throw new TransitioningDuringOnLeaveIsNotSupported(_currentState.GetType(), stateType, GetType());
            }
            _scheduledTransitions.Enqueue((stateType, admissionGeneration));
            return;
        }

        await ExecuteAndDrain(() => PerformSingleTransition(stateType, activation, cancellationToken), cancellationToken);
    }

    async Task ExecuteAndDrain(Func<Task> transition, CancellationToken cancellationToken)
    {
        IsTransitioning = true;
        try
        {
            await ExecuteTransition(async () =>
            {
                await transition();
                await DrainTransitions(cancellationToken);
            });
        }
        finally
        {
            FinishTransition();
        }
    }

    async Task DrainTransitions(CancellationToken cancellationToken)
    {
        while (_scheduledTransitions.TryDequeue(out var scheduledState))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_entryGeneration == scheduledState.AdmissionGeneration || await CanTransitionTo(scheduledState.TargetState))
            {
                _logger?.TransitioningTo(scheduledState.TargetState);
                await PerformSingleTransition(scheduledState.TargetState, StateActivation.Enter, cancellationToken);
            }
        }
    }

    void FinishTransition()
    {
        // A failed drain aborts all remaining in-memory admissions. Never replay them on an unrelated request.
        _scheduledTransitions.Clear();
        _isLeaving = false;
        IsTransitioning = false;
    }

    async Task PerformSingleTransition(Type stateType, StateActivation activation, CancellationToken cancellationToken)
    {
        // A cancelled activation is abandoned by Orleans and marked invalid, so the next write to the grain state would
        // throw an exception nobody observes. The token is checked between the steps instead, which ends the abandoned
        // transition as cancelled; nothing has been persisted by then because the state is written at the end.
        cancellationToken.ThrowIfCancellationRequested();
        var stateTypeBeforeTransition = _currentState.GetType();
        var storedStateBeforeTransition = State;

        _isLeaving = true;
        await OnBeforeLeavingState(_currentState);
        cancellationToken.ThrowIfCancellationRequested();
        State = await _currentState.OnLeave(State);
        if (!IsAwaitingEntry)
        {
            await ExecuteActions(_currentState, StateActionPhase.Exit, cancellationToken);
        }

        await OnAfterLeavingState(_currentState);
        _isLeaving = false;
        cancellationToken.ThrowIfCancellationRequested();

        _currentState = _states[stateType];
        _entryGeneration++;

        await OnBeforeEnteringState(_currentState);
        cancellationToken.ThrowIfCancellationRequested();
        State = await _currentState.OnEnter(State);
        var enters = activation == StateActivation.Enter && await ShouldExecuteEntryActions(_currentState);
        if (enters)
        {
            await ExecuteActions(_currentState, StateActionPhase.Entry, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();

        await OnAfterEnteringState(_currentState);
        cancellationToken.ThrowIfCancellationRequested();

        if (State is StateMachineState stateMachineState)
        {
            stateMachineState.CurrentState = _currentState.GetType().FullName!;
        }

        // A transition that neither moved to a different state nor produced a new stored-state instance leaves the
        // persisted document identical, so the write is skipped. The current-state type change captures the
        // StateMachineState.CurrentState update above; a new State reference captures every OnLeave/OnEnter result.
        if (_currentState.GetType() != stateTypeBeforeTransition || !ReferenceEquals(State, storedStateBeforeTransition))
        {
            await WriteStateAsync();
        }

        IsAwaitingEntry = activation == StateActivation.Await;
        cancellationToken.ThrowIfCancellationRequested();
        if (enters)
        {
            await OnEntered(_currentState);
        }

        if (!IsAwaitingEntry)
        {
            await ExecuteActions(_currentState, StateActionPhase.Running, cancellationToken);
        }
    }

    async Task ExecuteActions(IState<TStoredState> state, StateActionPhase phase, CancellationToken cancellationToken)
    {
        if (state is not IStateActions stateActions)
        {
            return;
        }

        var actions = phase switch
        {
            StateActionPhase.Entry => stateActions.EntryActions,
            StateActionPhase.Running => stateActions.RunningActions,
            _ => stateActions.ExitActions
        };

        _control ??= new(this);
        foreach (var action in actions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var context = new ActionContext(Identity, ServiceProvider)
            {
                StateMachine = _control,
                State = State,
                EntryKey = phase == StateActionPhase.Entry ? EntryKey : null
            };

            var result = await action.Execute(context, cancellationToken);
            if (!result.IsSuccess)
            {
                throw new StateActionFailed(state.GetType(), phase, result.Reason);
            }
        }
    }

    void ThrowIfNotAStateType(Type type)
    {
        if (!typeof(IState<TStoredState>).IsAssignableFrom(type))
        {
            throw new InvalidTypeForState(type);
        }
    }

    void ThrowIfUnknownStateType(Type type)
    {
        if (!_states.ContainsKey(type))
        {
            throw new UnknownStateTypeInStateMachine(type, GetType());
        }
    }

    sealed class StateMachineControl(StateMachine<TStoredState> machine) : IStateMachineControl
    {
        public GrainIdentity Identity => machine.Identity;

        public Task<bool> CanTransitionTo(Type stateType)
        {
            machine.ThrowIfNotAStateType(stateType);
            return machine.CanTransitionTo(stateType);
        }

        public Task<bool> TransitionTo(Type stateType) => machine.TryTransitionTo(stateType);
    }
}
