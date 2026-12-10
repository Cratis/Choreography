// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_reconciling_with_a_request;

public class and_another_request_wins_the_race : given.a_run
{
    readonly NodeExecutionKey _execution = NodeExecutionKey.RootOf("action");
    DecisionReceipt _receipt = null!;
    int _readsBefore;

    async Task Establish()
    {
        await Grain.Admit(Definition, Trigger);
        await Grain.CompleteNode(_execution, WorkflowAttempt.First, WorkflowNodeOutcome.Ambiguous("unknown"));
        _readsBefore = Reads;
        Journal.CompetingFacts =
        [
            new WorkflowNodeReconciled(_execution, WorkflowAttempt.First, "other"),
            new WorkflowNodeReconciledByRequest(_execution, WorkflowAttempt.First, "request-a"),
            new WorkflowNodeSkipped(_execution, "other chose")
        ];
    }

    async Task Because() => _receipt = await Receipts.Reconcile(_execution, WorkflowNodeOutcome.Succeeded("next"), "operator", "request-b");

    [Fact] void should_report_that_the_request_lost_the_race() => _receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.Conflict);
    [Fact] void should_name_the_winning_request() => _receipt.Winner!.Request.ShouldEqual(new DecisionRequestId("request-a"));
    [Fact] void should_return_the_winning_outcome() => _receipt.Winner!.Status.ShouldEqual(WorkflowNodeOutcomeStatus.Skipped);
    [Fact] void should_reload_the_journal() => Reads.ShouldEqual(_readsBefore + 1);
    [Fact] void should_only_record_one_reconciliation() => History.Count(item => item.Fact is WorkflowNodeReconciled).ShouldEqual(1);
}
