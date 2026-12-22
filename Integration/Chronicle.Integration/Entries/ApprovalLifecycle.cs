// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using Cratis.Choreography.Actions;
using Cratis.Choreography.Chronicle.Integration.Documents;
using Cratis.Choreography.Chronicle.StateMachines;
using Cratis.Choreography.StateMachines;

namespace Cratis.Choreography.Chronicle.Integration.Entries;

/// <summary>
/// Moves from <see cref="Received"/> to <see cref="Reviewed"/> on its own, and to <see cref="Approved"/> when the document is submitted.
/// </summary>
public class ApprovalLifecycle : DocumentLifecycle
{
    internal static ConcurrentDictionary<string, ApprovalRun> Runs { get; } = new();

    protected override Type InitialState => typeof(Received);

    public override IImmutableList<IState<Document>> CreateStates() => [new Received(), new Reviewed(), new Approved()];

    protected override Type ResolveState(Document? model) => InitialState;

    protected override void DefineTransitions(IStateMachineTransitions<Document> transitions) => transitions
        .On<DocumentSubmitted>().TransitionTo<Approved>();

    public class ApprovalRun
    {
        public ConcurrentQueue<string> Entered { get; } = new();

        public Type? FailingEntry { get; set; }
    }

    public abstract class ApprovalState : State<Document>
    {
        protected override IEnumerable<IAction> EntryActions => [CodeAction.Run(context =>
        {
            var run = Runs[context.Identity.Key];
            if (run.FailingEntry == GetType())
            {
                throw new InvalidOperationException($"Entering {GetType().Name} failed");
            }

            run.Entered.Enqueue(GetType().Name);
        })];
    }

    public class Received : ApprovalState
    {
        protected override IImmutableList<Type> AllowedTransitions => [typeof(Reviewed)];

        protected override IEnumerable<IAction> RunningActions => [CodeAction.Run(async _ => await StateMachine.TransitionTo<Reviewed>())];
    }

    public class Reviewed : ApprovalState
    {
        protected override IImmutableList<Type> AllowedTransitions => [typeof(Approved)];
    }

    public class Approved : ApprovalState;
}
