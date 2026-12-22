// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Actions;
using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.StateMachines;
using Cratis.Chronicle.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

public class SubscriptionMachine(SubscriptionJournal journal) : EventSourcedStateMachine<Subscription>
{
    protected override Type InitialState => typeof(Trial);

    public override IImmutableList<IState<Subscription>> CreateStates() => [new Trial(), new Active(), new Paused(), new Cancelled()];

    protected override Type ResolveState(Subscription? model) => model?.State ?? InitialState;

    /// <summary>
    /// Declares the transitions, reusing existing spec events for activation, pause, renewal, resume, and cancellation.
    /// </summary>
    /// <param name="transitions">The transitions to declare on.</param>
    protected override void DefineTransitions(IStateMachineTransitions<Subscription> transitions) => transitions
        .On<OrderApproved>().When(model => model.State == typeof(Active)).TransitionTo<Active>()
        .On<OrderEscalated>().TransitionTo<Paused>()
        .On<OrderPlaced>().TransitionTo<Active>()
        .On<OrderCancelled>().TransitionTo<Cancelled>();

    protected override Task OnModelChanged(Subscription? previous, Subscription? current, EventContext context)
    {
        journal.ModelChanges++;
        return Task.CompletedTask;
    }

    public abstract class SubscriptionState : State<Subscription>
    {
        protected override IEnumerable<IAction> EntryActions => [CodeAction.Run(async context =>
        {
            var log = context.Services.GetRequiredService<SubscriptionJournal>();
            log.Actions.Add($"{GetType().Name}.entry");
            log.EntryKeys.Add(context.EntryKey);
            await log.OnEntry();
        })];

        protected override IEnumerable<IAction> RunningActions => [CodeAction.Run(async context =>
        {
            var log = context.Services.GetRequiredService<SubscriptionJournal>();
            log.Actions.Add($"{GetType().Name}.running");
            await log.OnRunning();
            if (this is Active && context.State is Subscription { PauseOnRunning: true })
            {
                await StateMachine.TransitionTo<Paused>();
            }
        })];

        protected override IEnumerable<IAction> ExitActions => [CodeAction.Run(context =>
            context.Services.GetRequiredService<SubscriptionJournal>().Actions.Add($"{GetType().Name}.exit"))];
    }

    public class Trial : SubscriptionState
    {
        protected override IImmutableList<Type> AllowedTransitions => [typeof(Active)];
    }

    public class Active : SubscriptionState
    {
        protected override IImmutableList<Type> AllowedTransitions => [typeof(Active), typeof(Paused)];
    }

    public class Paused : SubscriptionState
    {
        protected override IImmutableList<Type> AllowedTransitions => [typeof(Active), typeof(Cancelled)];
    }

    public class Cancelled : SubscriptionState;
}
