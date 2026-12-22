// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Globalization;
using System.Reflection;
using Cratis.Choreography.StateMachines;
using Cratis.Chronicle.Events;
using Cratis.Chronicle.Projections;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Orleans.Storage;

namespace Cratis.Choreography.Chronicle.StateMachines;

/// <summary>
/// Represents a <see cref="StateMachine{TStoredState}"/> whose model is a Chronicle read model derived from events, and
/// whose transitions are driven by those events.
/// </summary>
/// <typeparam name="TModel">Type of read model the state machine follows.</typeparam>
/// <remarks>
/// <para>
/// Chronicle events are the only source of truth. The model is a read model Chronicle projects from them - declared
/// with model-bound projection attributes on <typeparamref name="TModel"/>, or in <see cref="DefineProjection"/> - and
/// the state machine only ever reads it. The current state is derived from the model by <see cref="ResolveState"/> whenever
/// the grain activates. Nothing is persisted unless <see cref="EventSourcedStateMachinesOptions.RecordEntries"/> is enabled,
/// in which case the last successful entry is recorded separately from the model.
/// </para>
/// <para>
/// The grain key is a <see cref="StateMachineKey"/> - the event store, namespace and event source the state machine
/// follows. When an event the state machine is interested in is appended, the integration activates the grain for its
/// event source, the grain re-reads the model, <see cref="OnModelChanged"/> is called, and the transitions declared in
/// <see cref="DefineTransitions"/> for the event are evaluated against the refreshed model.
/// </para>
/// <para>
/// <see cref="DefineProjection"/> and <see cref="DefineTransitions"/> are called at startup - on an instance created
/// without running any constructor, to learn which events the state machine needs - and again by each activation. They
/// must describe the state machine from its type alone: they must not use fields, constructor parameters or injected
/// services.
/// </para>
/// </remarks>
public abstract class EventSourcedStateMachine<TModel> : StateMachine<TModel>, IEventSourcedStateMachine
    where TModel : class
{
    readonly ReadModelStorage<TModel> _storage;
    StateMachineTransitions<TModel>? _transitions;
    ILogger? _logger;
    StateMachineEntries? _entries;
    long? _delivered;
    string? _enteringState;
    bool _activatedByDelivery;
    bool _continuedDelivery;
    bool _resumingRecordedEntry;
    bool _transitionsEvaluated;
    bool _isRefreshing;

    /// <summary>
    /// Initializes a new instance of the <see cref="EventSourcedStateMachine{TModel}"/> class.
    /// </summary>
    protected EventSourcedStateMachine()
        : this(new ReadModelStorage<TModel>())
    {
    }

    EventSourcedStateMachine(ReadModelStorage<TModel> storage)
        : base(storage)
    {
        _storage = storage;
    }

    /// <summary>
    /// Gets the declared transitions.
    /// </summary>
    internal StateMachineTransitions<TModel> Transitions => _transitions ??= DescribeTransitions();

    /// <summary>
    /// Gets the <see cref="StateMachineKey"/> of the state machine - the event source it follows and where its events live.
    /// </summary>
    protected StateMachineKey Key => _storage.Key;

    /// <summary>
    /// Gets the model as it currently is, or null while it has no instance.
    /// </summary>
    protected TModel? Model => State;

    /// <inheritdoc/>
    protected sealed override string? EntryKey => _delivered is { } number && _enteringState is { } state
        ? string.Create(CultureInfo.InvariantCulture, $"{Identity.Type}/{Identity.Key}/{state}/{number}")
        : null;

    bool CanRecordEntry => State is not StateMachineState && IsInActiveState;

    /// <inheritdoc/>
    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        _logger = ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger(GetType()) ?? NullLogger.Instance;
        _storage.Bind(ServiceProvider, StateMachineKey.Parse(this.GetPrimaryKeyString()));
        _activatedByDelivery = StateMachineDelivery.Matches(GetType(), Key);
        StateMachineDelivery.Clear();
        if (!typeof(StateMachineState).IsAssignableFrom(typeof(TModel)) &&
            ServiceProvider.GetService<IOptions<EventSourcedStateMachinesOptions>>()?.Value?.RecordEntries == true)
        {
            var provider = ServiceProvider.GetRequiredKeyedService<IGrainStorage>(WellKnownGrainStorageProviders.StateMachineEntries);
            _entries = new(provider, Identity.Type, Key);
        }

        return base.OnActivateAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task Refresh(StateMachineRefresh refresh)
    {
        StateMachineDelivery.Clear();
        if (_entries is not { } entries || State is StateMachineState)
        {
            var context = refresh.GetContext();
            var previous = State;
            await ReadStateAsync();
            var current = State;
            await OnModelChanged(previous, current, context);
            await ApplyTransitionsFor(refresh.EventType);
            return;
        }

        // Refused before anything changes, so that the delivery that is running keeps its context and its activation.
        ThrowIfBusy(_isRefreshing || IsTransitioning);
        _isRefreshing = true;
        try
        {
            await RefreshAndRecordEntries(refresh.EventType, refresh.GetContext(), entries);
        }
        catch
        {
            DeactivateOnIdle();
            throw;
        }
        finally
        {
            _delivered = null;
            _enteringState = null;
            _resumingRecordedEntry = false;
            _transitionsEvaluated = false;
            _isRefreshing = false;
        }
    }

    /// <summary>
    /// Check whether a state machine type describes its projection in code.
    /// </summary>
    /// <param name="stateMachineType">The type of state machine.</param>
    /// <returns>True if it overrides <see cref="DefineProjection"/>, false if not.</returns>
    internal static bool DefinesProjection(Type stateMachineType)
    {
        var method = stateMachineType.GetMethod(
            nameof(DefineProjection),
            BindingFlags.Instance | BindingFlags.NonPublic,
            [typeof(IProjectionBuilderFor<TModel>)])!;
        return method.DeclaringType != typeof(EventSourcedStateMachine<TModel>);
    }

    /// <summary>
    /// Describe the projection of the state machine on a builder.
    /// </summary>
    /// <param name="projection">The <see cref="IProjectionBuilderFor{TReadModel}"/> to describe it on.</param>
    internal void DescribeProjection(IProjectionBuilderFor<TModel> projection) => DefineProjection(projection);

    /// <summary>
    /// Describe the transitions of the state machine.
    /// </summary>
    /// <returns>The declared <see cref="StateMachineTransitions{TModel}"/>.</returns>
    internal StateMachineTransitions<TModel> DescribeTransitions()
    {
        var transitions = new StateMachineTransitions<TModel>();
        DefineTransitions(transitions);
        return transitions;
    }

    /// <summary>
    /// Describe the projection that maintains the model, when it is not declared by model-bound projection attributes on
    /// <typeparamref name="TModel"/>.
    /// </summary>
    /// <param name="projection">The <see cref="IProjectionBuilderFor{TReadModel}"/> to describe the projection on.</param>
    /// <remarks>
    /// Overriding this makes the integration register the projection with Chronicle. Leave it alone to use the
    /// model-bound projection attributes on <typeparamref name="TModel"/>, or a projection for it Chronicle already has.
    /// Calling <see cref="IProjectionBuilderFor{TReadModel}.Passive"/> is recommended: a passive model is computed from
    /// the event log on demand, so it always reflects the event that was just delivered.
    /// </remarks>
    protected virtual void DefineProjection(IProjectionBuilderFor<TModel> projection)
    {
    }

    /// <summary>
    /// Declare the transitions taken when events are delivered.
    /// </summary>
    /// <param name="transitions">The <see cref="IStateMachineTransitions{TModel}"/> to declare the transitions on.</param>
    /// <remarks>
    /// For a delivered event, the transitions declared for its type are evaluated in the order they are declared, against
    /// the model as it is after the event. The first one whose guards are satisfied and that the current state allows is
    /// taken; the rest are not evaluated.
    /// </remarks>
    protected virtual void DefineTransitions(IStateMachineTransitions<TModel> transitions)
    {
    }

    /// <summary>
    /// Resolve the state the state machine is in from its model.
    /// </summary>
    /// <param name="model">The model, or null while it has no instance.</param>
    /// <returns>The type of state the model says the state machine is in.</returns>
    /// <remarks>
    /// This is how the state machine finds its state when it activates - the state is never persisted, so it is always
    /// what the authoritative model says. The default is <see cref="StateMachine{TStoredState}.InitialState"/>.
    /// </remarks>
    protected virtual Type ResolveState(TModel? model) => InitialState;

    /// <summary>
    /// Called when a delivered event has been applied to the model, before any transition for the event is evaluated.
    /// </summary>
    /// <param name="previous">The model as it was before the event, or null when it had no instance.</param>
    /// <param name="current">The model as it is after the event, or null when it has no instance.</param>
    /// <param name="context">The <see cref="EventContext"/> of the delivered event.</param>
    /// <returns>Awaitable task.</returns>
    protected virtual Task OnModelChanged(TModel? previous, TModel? current, EventContext context) => Task.CompletedTask;

    /// <inheritdoc/>
    protected sealed override Type ResolveActivationState() => ResolveState(State);

    /// <inheritdoc/>
    protected sealed override async Task<StateActivation> ResolveActivation(Type stateType)
    {
        if (_entries is null || State is StateMachineState)
        {
            return await base.ResolveActivation(stateType);
        }

        await _entries.Read();
        if (_entries.State == stateType.FullName && !_entries.HasUnfinishedDelivery)
        {
            return StateActivation.Resume;
        }

        if (!_entries.Exists && CanEnterWithoutDelivery())
        {
            return StateActivation.Enter;
        }

        _logger?.AwaitingEntry(stateType, _entries.State);
        return StateActivation.Await;
    }

    /// <inheritdoc/>
    protected sealed override async Task ExecuteTransition(Func<Task> transition)
    {
        if (_entries is not { } entries || State is StateMachineState)
        {
            await base.ExecuteTransition(transition);
            return;
        }

        try
        {
            await entries.Read();
            await base.ExecuteTransition(transition);
        }
        catch when (_delivered is null)
        {
            // Refresh already retires the activation if it owns the transition.
            DeactivateOnIdle();
            throw;
        }
    }

    /// <inheritdoc/>
    protected sealed override async Task<bool> ShouldExecuteEntryActions(IState<TModel> state)
    {
        if (_entries is null || !CanRecordEntry)
        {
            return true;
        }

        _enteringState = state.GetType().FullName;
        await _entries.Read();
        if (_resumingRecordedEntry)
        {
            // Only the recorded entry itself is skipped. An entry its running actions request is a new one.
            _resumingRecordedEntry = false;
            _continuedDelivery = true;
            return false;
        }

        if (_delivered is not { } number || _continuedDelivery)
        {
            return true;
        }

        if (_entries.IsUnfinished(number) && _entries.State == _enteringState)
        {
            // The durable entry succeeded; continue with running actions in the context of this delivery.
            _continuedDelivery = true;
            return false;
        }

        return !_entries.Covers(number);
    }

    /// <inheritdoc/>
    protected sealed override async Task OnEntered(IState<TModel> state)
    {
        if (_entries is not null && CanRecordEntry)
        {
            await _entries.Write(state.GetType().FullName!, _delivered, ResolveActivationState().FullName!, _transitionsEvaluated);
            _continuedDelivery = _delivered.HasValue;
        }
    }

    async Task RefreshAndRecordEntries(Type eventType, EventContext context, StateMachineEntries entries)
    {
        var previous = State;
        await ReadStateAsync();
        var current = State;
        if (current is StateMachineState)
        {
            await OnModelChanged(previous, current, context);
            await ApplyTransitionsFor(eventType);
            return;
        }

        var number = checked((long)context.SequenceNumber.Value);
        _delivered = number;
        _continuedDelivery = false;
        await entries.Read();
        var covered = entries.Covers(number);
        if (!covered && IsAwaitingEntry && ResolveActivationState() != (await GetCurrentState()).GetType())
        {
            await EnterResolvedState();
        }

        await OnModelChanged(previous, current, context);
        if (covered && !_continuedDelivery)
        {
            _logger?.EntryAlreadyRecorded(number);
            return;
        }

        _transitionsEvaluated = entries.IsUnfinished(number) && entries.TransitionsEvaluated;
        if (!await ResumeRecordedEntry(entries) || !_transitionsEvaluated)
        {
            _transitionsEvaluated = true;
            await ApplyTransitionsFor(eventType);
        }

        if (await IsEntryDue(entries, number))
        {
            await CompleteEntry();
        }

        // A transition requested by someone else may be holding one this delivery requested, and could still fail.
        ThrowIfBusy(IsTransitioning);
        await entries.Finish(number);
    }

    bool CanEnterWithoutDelivery() => Model is not null && !_activatedByDelivery && _delivered is null;

    void ThrowIfBusy(bool isBusy)
    {
        if (isBusy)
        {
            throw new StateMachineIsBusy(GetType(), Key);
        }
    }

    /// <summary>
    /// Continues an unfinished delivery from the entry it recorded last, whether this is its retry or a newer delivery.
    /// </summary>
    /// <param name="entries">The recorded entries.</param>
    /// <returns>True if it continued, false if there is nothing to continue or the model has moved to another state since.</returns>
    async Task<bool> ResumeRecordedEntry(StateMachineEntries entries)
    {
        if (!IsAwaitingEntry || !CanRecordEntry || !entries.HasUnfinishedDelivery)
        {
            return false;
        }

        var resolvedState = (await GetCurrentState()).GetType().FullName;
        if (resolvedState != entries.State)
        {
            var recordedState = (await GetStates()).FirstOrDefault(state => state.GetType().FullName == entries.State);
            if (recordedState is null || resolvedState != entries.ResolvedState)
            {
                return false;
            }

            await AwaitEntryOf(recordedState.GetType());
        }

        _resumingRecordedEntry = true;
        await CompleteEntry();
        return true;
    }

    async Task<bool> IsEntryDue(StateMachineEntries entries, long number)
    {
        if (!IsAwaitingEntry || !CanRecordEntry || (Model is null && !entries.Exists))
        {
            return false;
        }

        return entries.IsUnfinished(number) || (await GetCurrentState()).GetType().FullName != entries.State;
    }

    async Task ApplyTransitionsFor(Type eventType)
    {
        foreach (var transition in Transitions.For(eventType))
        {
            if (!transition.IsAllowedFor(State))
            {
                _logger?.GuardNotSatisfied(eventType, transition.TargetState);
                continue;
            }

            if (!await CanTransitionTo(transition.TargetState))
            {
                _logger?.CurrentStateDoesNotAllowTransition(eventType, transition.TargetState);
                continue;
            }

            await TransitionTo(transition.TargetState);
            return;
        }
    }
}
