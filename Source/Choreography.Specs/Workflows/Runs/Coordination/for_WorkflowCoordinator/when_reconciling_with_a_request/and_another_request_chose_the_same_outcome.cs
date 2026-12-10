// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_reconciling_with_a_request;

public class and_another_request_chose_the_same_outcome : given.a_coordinator
{
    void Establish()
    {
        Admit([Trigger(), Action("a")], [Edge("trigger", "next", "a")]);
        Report(Root("a"), WorkflowNodeOutcome.Ambiguous("unknown"));
        Reconcile(Root("a"), WorkflowNodeOutcome.Succeeded("next"), "request-a");
    }

    void Because() => Reconcile(Root("a"), WorkflowNodeOutcome.Succeeded("next"), "request-b");

    [Fact] void should_report_that_the_execution_was_already_reconciled() => Receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.AlreadyDecided);
    [Fact] void should_name_the_winning_request() => Receipt.Winner!.Request.ShouldEqual(new DecisionRequestId("request-a"));
    [Fact] void should_record_nothing() => Decision.Events.ShouldBeEmpty();
}
