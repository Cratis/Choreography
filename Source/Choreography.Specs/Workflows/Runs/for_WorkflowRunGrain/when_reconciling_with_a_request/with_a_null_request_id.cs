// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_reconciling_with_a_request;

public class with_a_null_request_id : given.a_run
{
    readonly NodeExecutionKey _execution = NodeExecutionKey.RootOf("action");
    DecisionReceipt _receipt = null!;

    async Task Establish()
    {
        await Grain.Admit(Definition, Trigger);
        await Grain.CompleteNode(_execution, WorkflowAttempt.First, WorkflowNodeOutcome.Ambiguous("unknown"));
    }

    async Task Because() => _receipt = await Receipts.Reconcile(_execution, WorkflowNodeOutcome.Succeeded("next"), "operator", null!);

    [Fact] void should_accept_the_reconciliation() => _receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.Accepted);
    [Fact] void should_record_one_reconciliation() => History.Count(item => item.Fact is WorkflowNodeReconciled).ShouldEqual(1);
    [Fact] void should_not_record_a_by_request_fact() => History.Count(item => item.Fact is WorkflowNodeReconciledByRequest).ShouldEqual(0);
}
