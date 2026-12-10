// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Contracts;
using Cratis.Choreography.Workflows.Graphs;

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_resolving_a_wait_with_a_request;

public class and_the_wait_expired : given.a_coordinator
{
    void Establish()
    {
        Admit([Trigger(), SignalWait("wait", TimeSpan.FromMinutes(1))], [Edge("trigger", "next", "wait")]);
        Now = Now.AddMinutes(2);
        ExpireWaitsAt(Now);
    }

    void Because() => ResolveWaitOf(Root("wait"), "resumed", request: "request-a");

    [Fact] void should_report_a_conflict() => Receipt.Outcome.ShouldEqual(DecisionReceiptOutcome.Conflict);

    [Fact] void should_return_the_expiry_as_the_winner() => Receipt.Winner.ShouldEqual(
        new RecordedDecision(DecisionRequestId.None, WorkflowActor.System, WorkflowNodeOutcomeStatus.Succeeded, WellKnownOutlets.Expired, WorkflowData.Empty));

    [Fact] void should_record_nothing() => Decision.Events.ShouldBeEmpty();
}
