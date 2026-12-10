// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_reconciling_with_a_request;

public class an_execution_that_is_not_ambiguous : given.a_coordinator
{
    void Establish() => Admit([Trigger(), Action("a")], [Edge("trigger", "next", "a")]);

    void Because() => Reconcile(Root("a"), WorkflowNodeOutcome.Succeeded("next"), "request-a");

    [Fact] void should_refuse_without_a_winner() => Receipt.ShouldEqual(new DecisionReceipt(DecisionReceiptOutcome.Refused, "request-a", null));
    [Fact] void should_record_nothing() => Decision.Events.ShouldBeEmpty();
}
