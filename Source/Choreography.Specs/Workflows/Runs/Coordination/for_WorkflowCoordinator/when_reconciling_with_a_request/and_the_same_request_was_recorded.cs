// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_reconciling_with_a_request;

public class and_the_same_request_was_recorded : given.a_coordinator
{
    DecisionReceipt _original = null!;

    void Establish()
    {
        Admit([Trigger(), Action("a")], [Edge("trigger", "next", "a")]);
        Report(Root("a"), WorkflowNodeOutcome.Ambiguous("unknown"));
        Reconcile(Root("a"), WorkflowNodeOutcome.Failed("provider rejected it"), "request-a");
        _original = Receipt;
    }

    void Because() => Reconcile(Root("a"), WorkflowNodeOutcome.Failed("it was rejected"), "request-a");

    [Fact] void should_accept_the_retry() => Receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.Accepted);
    [Fact] void should_return_the_original_receipt() => Receipt.ShouldEqual(_original);
    [Fact] void should_record_nothing() => Decision.Events.ShouldBeEmpty();
}
