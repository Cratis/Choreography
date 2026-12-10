// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Waits;

namespace Cratis.Choreography.Workflows.Runs.Coordination;

/// <summary>
/// Builds receipts from the decisions actually recorded for a run.
/// </summary>
public static class DecisionReceipts
{
    /// <summary>
    /// Finds the resolution recorded for a wait.
    /// </summary>
    /// <param name="state">The run's state.</param>
    /// <param name="wait">The wait to look up.</param>
    /// <returns>The recorded decision, or null if the wait was not resolved.</returns>
    public static RecordedDecision? WinnerOfWait(WorkflowRunState state, WorkflowWaitId wait) =>
        state.DecidedWaits.TryGetValue(wait, out var winner) ? winner : null;

    /// <summary>
    /// Finds the decision recorded for an ambiguous execution.
    /// </summary>
    /// <param name="state">The run's state.</param>
    /// <param name="execution">The execution to look up.</param>
    /// <returns>The recorded decision, or null if the execution was not reconciled.</returns>
    public static RecordedDecision? WinnerOfReconciliation(WorkflowRunState state, NodeExecutionKey execution)
    {
        if (!state.Reconciliations.TryGetValue(execution, out var reconciliation) || !state.Executions.TryGetValue(execution, out var recorded))
        {
            return null;
        }

        WorkflowNodeOutcomeStatus? status = recorded.Status switch
        {
            NodeExecutionStatus.Succeeded => WorkflowNodeOutcomeStatus.Succeeded,
            NodeExecutionStatus.Skipped => WorkflowNodeOutcomeStatus.Skipped,
            NodeExecutionStatus.Failed => WorkflowNodeOutcomeStatus.Failed,
            _ => null
        };
        return status is { } chosen ? new(reconciliation.Request, reconciliation.Actor, chosen, recorded.Outlet, recorded.Output) : null;
    }

    /// <summary>
    /// Answers a request based on whether a decision was already recorded or was just made.
    /// </summary>
    /// <param name="before">The winner before the request.</param>
    /// <param name="after">The winner after the request.</param>
    /// <param name="request">The caller's request id.</param>
    /// <param name="isSame">Whether the recorded decision agrees with the caller's choice.</param>
    /// <returns>The receipt for the request.</returns>
    public static DecisionReceipt For(RecordedDecision? before, RecordedDecision? after, DecisionRequestId request, Func<RecordedDecision, bool> isSame)
    {
        if (before is null)
        {
            return new(after is null ? DecisionReceiptOutcome.Refused : DecisionReceiptOutcome.Accepted, request, after);
        }

        if (!isSame(before))
        {
            return new(DecisionReceiptOutcome.Conflict, request, before);
        }

        var outcome = request != DecisionRequestId.None && request == before.Request
            ? DecisionReceiptOutcome.Accepted
            : DecisionReceiptOutcome.AlreadyDecided;
        return new(outcome, request, before);
    }
}
