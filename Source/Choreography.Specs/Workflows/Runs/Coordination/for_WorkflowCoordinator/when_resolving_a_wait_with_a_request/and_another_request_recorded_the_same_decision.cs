// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_resolving_a_wait_with_a_request;

public class and_another_request_recorded_the_same_decision : given.a_coordinator
{
    void Establish()
    {
        Admit([Trigger(), SignalWait("wait", TimeSpan.Zero)], [Edge("trigger", "next", "wait")]);
        ResolveWaitOf(Root("wait"), "resumed", request: "request-a");
    }

    void Because() => ResolveWaitOf(Root("wait"), "resumed", request: "request-b");

    [Fact] void should_report_that_the_wait_was_already_decided() => Receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.AlreadyDecided);
    [Fact] void should_name_the_winning_request() => Receipt.Winner!.Request.ShouldEqual(new DecisionRequestId("request-a"));
    [Fact] void should_record_nothing() => Decision.Events.ShouldBeEmpty();
}
