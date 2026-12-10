// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_resolving_a_wait_with_a_request;

public class without_a_request : given.a_coordinator
{
    void Establish() => Admit([Trigger(), SignalWait("wait", TimeSpan.Zero)], [Edge("trigger", "next", "wait")]);

    void Because() => ResolveWaitOf(Root("wait"), "resumed", request: DecisionRequestId.None);

    [Fact] void should_accept_the_resolution() => Receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.Accepted);
    [Fact] void should_return_a_winner_without_a_request_id() => Receipt.Winner!.Request.ShouldEqual(DecisionRequestId.None);
    [Fact] void should_not_record_a_request_fact() => Recorded<WorkflowWaitResolvedByRequest>().ShouldBeEmpty();
}
