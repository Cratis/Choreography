// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using Cratis.Choreography.Actions;
using Cratis.Choreography.Chronicle.Integration.Documents;
using Cratis.Choreography.Chronicle.StateMachines;
using Cratis.Choreography.StateMachines;
using Orleans.Placement;

namespace Cratis.Choreography.Chronicle.Integration.Entries;

[PreferLocalPlacement]
public class RecordedDocumentLifecycle : DocumentLifecycle
{
    internal static ConcurrentDictionary<string, ConcurrentQueue<string?>> EntryKeys { get; } = new();

    protected override Type InitialState => typeof(Draft);

    public override IImmutableList<IState<Document>> CreateStates() => [new Draft(), new RecordedSubmitted()];

    protected override Type ResolveState(Document? model) => model is { Submitted: true } ? typeof(RecordedSubmitted) : InitialState;

    /// <summary>
    /// Declares the transitions. DocumentSubmitted is delivered on the cold activation with a model that already resolves to Submitted.
    /// </summary>
    /// <param name="transitions">The transitions to declare on.</param>
    protected override void DefineTransitions(IStateMachineTransitions<Document> transitions) => transitions
        .On<DocumentSubmitted>().When(document => document.Submitted).TransitionTo<RecordedSubmitted>()
        .On<DocumentWithdrawn>().TransitionTo<Draft>();

    public class RecordedSubmitted : State<Document>
    {
        protected override IEnumerable<IAction> EntryActions => [CodeAction.Run(context =>
        {
            EntryKeys.GetOrAdd(context.Identity.Key, _ => new()).Enqueue(context.EntryKey);
        })];

        protected override IImmutableList<Type> AllowedTransitions => [typeof(Draft)];
    }
}
