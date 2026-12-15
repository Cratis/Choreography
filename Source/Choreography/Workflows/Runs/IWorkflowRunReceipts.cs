// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Contracts;
using Cratis.Choreography.Workflows.Graphs;
using Cratis.Choreography.Workflows.Waits;
using Orleans.CodeGeneration;

namespace Cratis.Choreography.Workflows.Runs;

/// <summary>
/// Defines workflow run decisions that return a receipt. Keyed by the same <see cref="WorkflowRunKey"/> text as <see cref="IWorkflowRun"/>.
/// </summary>
[Version(1)]
public interface IWorkflowRunReceipts : IGrainWithStringKey
{
    /// <summary>
    /// Resolves an open wait and returns a receipt with the resolution that was recorded, if any.
    /// </summary>
    /// <param name="wait">The <see cref="WorkflowWaitId"/>.</param>
    /// <param name="outlet">The <see cref="OutletName"/> to leave through.</param>
    /// <param name="payload">What came with the resolution.</param>
    /// <param name="actor">The <see cref="WorkflowActor"/> who resolved it.</param>
    /// <param name="request">The id of the request, or <see cref="DecisionRequestId.None"/>.</param>
    /// <returns>The <see cref="DecisionReceipt"/>.</returns>
    /// <remarks>
    /// A newly recorded resolution is accepted. Repeating its non-empty request id with the same outlet and payload
    /// returns the same receipt. With another id, the same choice is already decided; a different choice conflicts.
    /// If there is no recorded resolution and this request cannot resolve the wait, it is refused.
    /// </remarks>
    Task<DecisionReceipt> ResolveWait(WorkflowWaitId wait, OutletName outlet, WorkflowData payload, WorkflowActor actor, DecisionRequestId request);

    /// <summary>
    /// Reconciles an ambiguous execution and returns a receipt with the outcome that was recorded, if any.
    /// </summary>
    /// <param name="execution">The <see cref="NodeExecutionKey"/> whose outcome was ambiguous.</param>
    /// <param name="outcome">The chosen <see cref="WorkflowNodeOutcome"/>.</param>
    /// <param name="actor">The <see cref="WorkflowActor"/> who chose it.</param>
    /// <param name="request">The id of the request, or <see cref="DecisionRequestId.None"/>.</param>
    /// <returns>The <see cref="DecisionReceipt"/>.</returns>
    /// <remarks>
    /// A newly recorded decision is accepted. Repeating its non-empty request id with the same status and, for success,
    /// the same outlet and output returns the same receipt. With another id, the same choice is already decided;
    /// a different choice conflicts. If there is no recorded decision and the request cannot reconcile the execution, it is refused.
    /// </remarks>
    Task<DecisionReceipt> Reconcile(NodeExecutionKey execution, WorkflowNodeOutcome outcome, WorkflowActor actor, DecisionRequestId request);

    /// <summary>
    /// Gets the resolution recorded for a wait, without deciding anything.
    /// </summary>
    /// <param name="wait">The <see cref="WorkflowWaitId"/>.</param>
    /// <returns>The <see cref="RecordedDecision"/>, or null if the wait has no recorded resolution.</returns>
    Task<RecordedDecision?> GetWaitDecision(WorkflowWaitId wait);

    /// <summary>
    /// Gets the decision recorded for an ambiguous execution, without deciding anything.
    /// </summary>
    /// <param name="execution">The <see cref="NodeExecutionKey"/>.</param>
    /// <returns>The <see cref="RecordedDecision"/>, or null if the execution has no recorded reconciliation.</returns>
    Task<RecordedDecision?> GetExecutionDecision(NodeExecutionKey execution);
}
