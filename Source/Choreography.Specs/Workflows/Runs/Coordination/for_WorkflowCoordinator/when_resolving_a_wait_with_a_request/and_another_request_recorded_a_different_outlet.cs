// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Graphs;

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_resolving_a_wait_with_a_request;

public class and_another_request_recorded_a_different_outlet : given.a_coordinator
{
    void Establish()
    {
        Admit([Trigger(), Approval("wait", TimeSpan.Zero)], [Edge("trigger", "next", "wait")]);
        ResolveWaitOf(Root("wait"), "approved", request: "request-a");
    }

    void Because() => ResolveWaitOf(Root("wait"), "rejected", request: "request-b");

    [Fact] void should_report_a_conflict() => Receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.Conflict);
    [Fact] void should_return_the_winning_outlet() => Receipt.Winner!.Outlet.ShouldEqual(WellKnownOutlets.Approved);
    [Fact] void should_record_nothing() => Decision.Events.ShouldBeEmpty();
}
