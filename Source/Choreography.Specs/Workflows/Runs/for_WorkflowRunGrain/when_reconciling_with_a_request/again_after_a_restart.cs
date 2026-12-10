// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_reconciling_with_a_request;

public class again_after_a_restart : given.a_run
{
    readonly NodeExecutionKey _execution = NodeExecutionKey.RootOf("action");
    DecisionReceipt _original = null!;
    DecisionReceipt _receipt = null!;

    async Task Establish()
    {
        await Grain.Admit(Definition, Trigger);
        await Grain.CompleteNode(_execution, WorkflowAttempt.First, WorkflowNodeOutcome.Ambiguous("unknown"));
        _original = await Receipts.Reconcile(_execution, WorkflowNodeOutcome.Succeeded("next"), "operator", "request-a");
        await Reactivate();
    }

    async Task Because() => _receipt = await Receipts.Reconcile(_execution, WorkflowNodeOutcome.Succeeded("next"), "operator", "request-a");

    [Fact] void should_accept_the_retry() => _receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.Accepted);
    [Fact] void should_return_the_original_receipt() => _receipt.ShouldEqual(_original);
    [Fact] void should_only_record_one_reconciliation() => History.Count(item => item.Fact is WorkflowNodeReconciled).ShouldEqual(1);
    [Fact] void should_only_record_one_winning_request() => History.Count(item => item.Fact is WorkflowNodeReconciledByRequest).ShouldEqual(1);
}
