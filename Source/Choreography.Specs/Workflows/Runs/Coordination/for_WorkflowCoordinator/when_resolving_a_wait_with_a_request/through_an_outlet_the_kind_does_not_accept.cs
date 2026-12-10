// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_resolving_a_wait_with_a_request;

public class through_an_outlet_the_kind_does_not_accept : given.a_coordinator
{
    void Establish() => Admit([Trigger(), Approval("wait", TimeSpan.Zero)], [Edge("trigger", "next", "wait")]);

    void Because() => ResolveWaitOf(Root("wait"), "expired", request: "request-a");

    [Fact] void should_refuse_without_a_winner() => Receipt.ShouldEqual(new DecisionReceipt(DecisionReceiptOutcome.Refused, "request-a", null));
    [Fact] void should_leave_the_wait_open() => StatusOf(Root("wait")).ShouldEqual(NodeExecutionStatus.Waiting);
    [Fact] void should_record_nothing() => Decision.Events.ShouldBeEmpty();
}
