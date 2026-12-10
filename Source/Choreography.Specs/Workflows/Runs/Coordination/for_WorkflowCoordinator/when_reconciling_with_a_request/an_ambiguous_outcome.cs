// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_reconciling_with_a_request;

public class an_ambiguous_outcome : given.a_coordinator
{
    void Establish()
    {
        Admit([Trigger(), Action("a"), Action("b")], [Edge("trigger", "next", "a"), Edge("a", "next", "b")]);
        Report(Root("a"), WorkflowNodeOutcome.Ambiguous("unknown"));
    }

    void Because() => Reconcile(Root("a"), WorkflowNodeOutcome.Succeeded("next", "{\"count\":1}"), "request-a");

    [Fact] void should_accept_the_request() => Receipt.ShouldEqual(new DecisionReceipt(
        DecisionReceiptOutcome.Accepted,
        "request-a",
        new("request-a", "operator", WorkflowNodeOutcomeStatus.Succeeded, "next", "{\"count\":1}")));

    [Fact] void should_record_the_request_between_the_reconciliation_and_its_outcome() => Decision.Events.Take(3).Select(fact => fact.GetType())
        .SequenceEqual([typeof(WorkflowNodeReconciled), typeof(WorkflowNodeReconciledByRequest), typeof(WorkflowNodeSucceeded)]).ShouldBeTrue();
}
