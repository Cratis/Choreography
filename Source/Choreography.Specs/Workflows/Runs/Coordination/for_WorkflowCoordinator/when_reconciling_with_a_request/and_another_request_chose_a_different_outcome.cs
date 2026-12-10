// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_reconciling_with_a_request;

public class and_another_request_chose_a_different_outcome : given.a_coordinator
{
    void Establish()
    {
        Admit([Trigger(), Action("a")], [Edge("trigger", "next", "a")]);
        Report(Root("a"), WorkflowNodeOutcome.Ambiguous("unknown"));
        Reconcile(Root("a"), WorkflowNodeOutcome.Succeeded("next"), "request-a");
    }

    void Because() => Reconcile(Root("a"), WorkflowNodeOutcome.Failed("too late"), "request-b");

    [Fact] void should_report_a_conflict() => Receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.Conflict);
    [Fact] void should_return_the_winning_status() => Receipt.Winner!.Status.ShouldEqual(WorkflowNodeOutcomeStatus.Succeeded);
    [Fact] void should_record_nothing() => Decision.Events.ShouldBeEmpty();
}
