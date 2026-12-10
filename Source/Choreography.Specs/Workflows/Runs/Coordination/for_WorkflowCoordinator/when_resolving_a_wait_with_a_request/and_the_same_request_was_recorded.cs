// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_resolving_a_wait_with_a_request;

public class and_the_same_request_was_recorded : given.a_coordinator
{
    DecisionReceipt _original = null!;

    void Establish()
    {
        Admit([Trigger(), SignalWait("wait", TimeSpan.Zero)], [Edge("trigger", "next", "wait")]);
        ResolveWaitOf(Root("wait"), "resumed", request: "request-a");
        _original = Receipt;
    }

    void Because() => ResolveWaitOf(Root("wait"), "resumed", request: "request-a", actor: "someone-else");

    [Fact] void should_accept_the_retry() => Receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.Accepted);
    [Fact] void should_return_the_original_receipt() => Receipt.ShouldEqual(_original);
    [Fact] void should_record_nothing() => Decision.Events.ShouldBeEmpty();
}
