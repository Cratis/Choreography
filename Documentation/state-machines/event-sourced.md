---
title: Event-sourced state machines
description: Drive a grain's state machine from Chronicle events, with a Chronicle read model as its model and optional recording of completed entry actions.
---

A grain that follows a business process - an order that is placed, approved and shipped, a ticket that is opened,
assigned and resolved - usually ends up keeping its own copy of what the events already say. It persists a status,
subscribes to the events that should change it, and hopes the two never disagree. When a handler fails halfway, or
the grain storage is restored from a different point in time than the event log, they do disagree, and nothing tells
you which one is right.

`EventSourcedStateMachine<TModel>` in the `Cratis.Choreography.Chronicle` package removes the copy. The events in
Cratis Chronicle are the only source of truth. The model is a Chronicle read model projected from them, the grain only
ever reads it, and the state machine's current state is derived from the model every time the grain activates. Events
the state machine is interested in are delivered to it, the model is re-read, and the transitions you declare for the
event decide where it goes next.

```mermaid
sequenceDiagram
    participant Log as Chronicle event log
    participant Projection as Projection (read model)
    participant Reactor as State machine reactor
    participant Grain as EventSourcedStateMachine
    Log->>Projection: OrderApproved
    Log->>Reactor: OrderApproved
    Reactor->>Reactor: wait until a materialized model has caught up
    Reactor->>Grain: Refresh (store, namespace, event source)
    Grain->>Projection: GetInstanceById(event source)
    Grain->>Grain: OnModelChanged(previous, current, context)
    Grain->>Grain: transitions for OrderApproved, guarded by the model
```

## Define a state machine

A state machine names its model, its states and the transitions events drive. The model is an ordinary Chronicle
read model. This one uses model-bound projection attributes, and is passive, which is the recommended choice for a
state machine (see [read model lag](event-sourced-hosting.md)):

```csharp
using Cratis.Chronicle.Events;
using Cratis.Chronicle.Projections.ModelBound;
using Cratis.Chronicle.ReadModels;

[EventType]
public record OrderPlaced(string Customer);

[EventType]
public record OrderApproved;

[EventType]
public record OrderShipped;

public enum OrderStatus
{
    Placed = 0,
    Approved = 1,
    Shipped = 2
}

[Passive]
[FromEvent<OrderPlaced>]
public record Order(
    string Customer,
    [SetValue<OrderApproved>(OrderStatus.Approved)]
    [SetValue<OrderShipped>(OrderStatus.Shipped)]
    OrderStatus Status);
```

The states are the same `State<TStoredState>` types any [state machine](index.md) uses, with the model as the
stored state:

```csharp
using System.Collections.Immutable;
using Cratis.Choreography.StateMachines;

public class Placed : State<Order>
{
    protected override IImmutableList<Type> AllowedTransitions => [typeof(Approved)];
}

public class Approved : State<Order>
{
    protected override IImmutableList<Type> AllowedTransitions => [typeof(Shipped)];
}

public class Shipped : State<Order>;
```

The grain derives `EventSourcedStateMachine<TModel>`. Its grain interface derives `IEventSourcedStateMachine`, a
string-keyed grain interface:

```csharp
using System.Collections.Immutable;
using Cratis.Choreography.Chronicle.StateMachines;
using Cratis.Choreography.StateMachines;

public interface IOrderProcess : IEventSourcedStateMachine
{
    Task<bool> CanBeShipped();
}

public class OrderProcess : EventSourcedStateMachine<Order>, IOrderProcess
{
    protected override Type InitialState => typeof(Placed);

    public override IImmutableList<IState<Order>> CreateStates() => [new Placed(), new Approved(), new Shipped()];

    public async Task<bool> CanBeShipped() => await GetCurrentState() is Approved;

    protected override void DefineTransitions(IStateMachineTransitions<Order> transitions) => transitions
        .On<OrderApproved>().When(order => order.Customer.Length > 0).TransitionTo<Approved>()
        .On<OrderShipped>().TransitionTo<Shipped>();

    protected override Type ResolveState(Order? model) => model?.Status switch
    {
        OrderStatus.Approved => typeof(Approved),
        OrderStatus.Shipped => typeof(Shipped),
        _ => InitialState
    };
}
```

The model needs no `[StorageProvider]` attribute: it is read from Chronicle and never written by the grain.
No grain storage provider is needed unless you opt in to recording entries. Inside the grain, the protected `Model` property gives the model as the grain
last read it, and `Key` gives its `StateMachineKey`.

## Declare the transitions

`DefineTransitions` declares what each event does:

- `On<TEvent>()` names an event type marked with `[EventType]`, or an interface or abstract type that event types
  implement, which then matches every event type implementing it. Anything else fails startup with
  `TransitionEventIsNotAnEventType`.
- `When(guard)` receives the model as it is after the event. Calling it more than once requires every guard to hold,
  and a guarded transition is never taken while the model has no instance.
- `TransitionTo<TState>()` completes the transition. `TState` must be a state of the same model.

For a delivered event, the transitions declared for its type are evaluated in declaration order. The first whose
guards hold and that the current state allows through `CanTransitionTo` is taken, and the rest are skipped. A
transition that is not taken because of a guard or the current state is skipped without an error.

## Define the projection in code

When the model has no model-bound attributes, describe its projection in `DefineProjection`. It is the same builder an
`IProjectionFor<TModel>` gets:

```csharp
protected override void DefineProjection(IProjectionBuilderFor<Ticket> projection) => projection
    .Passive()
    .From<TicketOpened>()
    .From<TicketAssigned>()
    .From<TicketResolved>(_ => _.Set(ticket => ticket.Resolved).ToValue(true));
```

Overriding it makes the integration register the projection with Chronicle. Leave it alone when the model carries
model-bound attributes, or when Chronicle already discovers a projection for the model; defining a second one fails
startup, as [hosting event-sourced state machines](event-sourced-hosting.md) explains.

## What happens when an event is delivered

1. The reactor finds the grain for the event's event store, namespace and event source.
2. The grain re-reads the model through `IReadModels.GetInstanceById`.
3. `OnModelChanged(previous, current, context)` is called with the model the grain held before the re-read, the model
   after it, and the event's `EventContext`. Either model is `null` while there is no instance.
4. The transitions declared for the event type are evaluated against the refreshed model.

A grain that the delivery itself activates has already read a model that includes the event, so `previous` and `current`
can be the same instance, and `ResolveState` has already put it in the state that model implies. The declared
transition is then usually refused, because the state the grain is already in does not allow its own target, and
nothing happens. Do not rely on `previous` differing from `current`.

When the grain activates, `ResolveState(model)` (by default `InitialState`) decides its state. The model is still
what determines the state after a restart, deactivation, or move to another silo. Make `ResolveState` agree with your
transitions. `ResolveActivationState()` is sealed here and calls `ResolveState`. By default, the grain persists
nothing and runs entry actions every time it activates.

## Record state entries

Enable [`RecordEntries`](event-sourced-hosting.md#configure-entry-recording) to remember the last completed entry
separately from the model. If the state matches the record on reactivation and its delivery finished, only the running
actions run. If a delivery is unfinished, activation waits for its retry or for a newer event, even when the states match.
If the state differs from a finished record, entry and running actions wait for a newer event on the machine's own
event source.

A retry, or a newer event that arrives first, continues an unfinished delivery from the recorded state. It runs that
state's running actions, does not repeat its entry, and then evaluates the event's declared transitions unless the
record says that delivery already did. This also holds when transitions had moved the machine beyond the state
`ResolveState` returns. If the model has since moved to a different state, the machine continues from that state instead.

A recording machine handles one delivery at a time. If the grain is reentrant, a delivery that arrives while another
delivery or transition is running fails with `StateMachineIsBusy`, and Chronicle retries it. The running work is not affected.

If there is no record yet, a plain activation in an existing model runs entry actions and records the state without
a sequence number. An activation for a reactor delivery can record the sequence number even for the first entry.
A machine without a model instance or an entry record runs neither entry nor running actions on activation.

Entry actions are **at-least-once**. A failed delivery resumes at the entry that failed. It does not repeat the last
recorded state's entry actions, but may repeat running actions to reach the next entry. Use the
[entry key](../actions.md#actions-in-a-state-machine) to deduplicate external effects where they are applied. Two
activations that overlap while the actions run can both run them. A stale read fails the delivery before it proceeds,
and a stale write fails rather than overwriting the other activation's record.

| Failure point | What happens next |
| --- | --- |
| Before an entry's actions | The delivery fails; the retry runs the pending entry actions. |
| During or after entry actions, before the entry record is written | The retry runs all actions for that unrecorded entry again with the same entry key. |
| The entry record write fails or its outcome is unknown | The retry reads the record. If the write landed, it skips those entry actions; otherwise it repeats them. |
| In a declared transition, after the delivery recorded an earlier state | The retry continues from the recorded state and takes the declared transition from there. |
| After writing an entry record, before all of the delivery's actions finish | The retry can run the recorded state's running actions with the original delivery number, but does not repeat its entry actions. A subsequent entry uses that same delivery number in its key. |
| After all actions, before recording the delivery as finished | If the finish write did not land, the retry resumes from the last recorded entry. Its running actions can repeat. |
| After recording the delivery as finished, before Chronicle acknowledges it | The retry refreshes the model and calls `OnModelChanged`, but skips recorded entry actions and declared transitions. |

A replay still refreshes the model and calls `OnModelChanged`. Deliveries below the recorded sequence number, or equal
to it when the record is finished, skip declared transitions and entry actions. An entry without a causing event does
not advance the recorded number, so an older replayed event can still cause an entry if its number is not covered.
A newer event can enter a state again, including a transition to the same state. If an action moves the machine on
before a waiting entry, that waiting state's entry and exit actions are skipped.

After a rebuild, a rewind, or a redaction that changes the resolved state, the grain waits for a newer delivery and
resolves the model again before evaluating transitions. Drive state changes with the machine's own events: a model
change through a join or a time-based `ResolveState` cannot complete the entry on its own. The same wait applies to
running actions. A state the model has already passed through is entered only if the transitions visit it.

## Grain keys and namespaces

A state machine's grain key is a `StateMachineKey`: `{eventStore}/{namespace}/{eventSourceId}`. The event store and
namespace are part of the key, so the same event source in two namespaces - two tenants - is two grains, and each
reads its model from its own namespace. The event source id may contain `/`; the event store name and namespace may
not, and a key that cannot be formatted or parsed throws `InvalidStateMachineKey`.

Get a state machine from application code with the `IGrainFactory` extensions:

```csharp
using Cratis.Chronicle;
using Cratis.Choreography.Chronicle.StateMachines;

public class OrderShipping(IGrainFactory grainFactory, IEventStore eventStore)
{
    public Task<bool> CanBeShipped(string orderId) =>
        grainFactory.GetEventSourcedStateMachine<IOrderProcess>(eventStore, orderId).CanBeShipped();
}
```

Passing the request's tenant-resolved `IEventStore` picks the namespace it is bound to. There are overloads taking an
explicit `EventStoreName`, event source id and optional namespace (the default namespace when omitted), and one taking
a `StateMachineKey`.

The grain reaches Chronicle through `IStateMachineEventStores`, which asks `IChronicleClient` for the event store of
the namespace in its key. It never uses a scoped, request-resolved `IEventStore`, because a grain has no request.

The next page, [hosting event-sourced state machines](event-sourced-hosting.md), registers them with Chronicle and
covers the options, read model lag and failures.
