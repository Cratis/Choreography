// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_reconciling_with_a_request;

public class and_it_was_reconciled_without_a_request : given.a_coordinator
{
    void Establish()
    {
        Admit([Trigger(), Action("a")], [Edge("trigger", "next", "a")]);
        Report(Root("a"), WorkflowNodeOutcome.Ambiguous("unknown"));
        Reconcile(Root("a"), WorkflowNodeOutcome.Succeeded("next"));
    }

    void Because() => Reconcile(Root("a"), WorkflowNodeOutcome.Succeeded("next"), "request-b");

    [Fact] void should_report_that_the_execution_was_already_reconciled() => Receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.AlreadyDecided);
    [Fact] void should_return_the_winner_without_a_request_id() => Receipt.Winner!.Request.ShouldEqual(DecisionRequestId.None);
    [Fact] void should_not_record_a_request_fact() => History.OfType<WorkflowNodeReconciledByRequest>().ShouldBeEmpty();
}
