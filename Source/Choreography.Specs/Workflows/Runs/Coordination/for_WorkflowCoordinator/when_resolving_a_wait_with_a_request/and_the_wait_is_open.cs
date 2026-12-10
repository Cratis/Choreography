// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.Coordination.for_WorkflowCoordinator.when_resolving_a_wait_with_a_request;

public class and_the_wait_is_open : given.a_coordinator
{
    void Establish() => Admit(
        [Trigger(), SignalWait("wait", TimeSpan.Zero), Action("next")],
        [Edge("trigger", "next", "wait"), Edge("wait", "resumed", "next")]);

    void Because() => ResolveWaitOf(Root("wait"), "resumed", request: "request-a", payload: "{\"answer\":42}");

    [Fact] void should_accept_the_request() => Receipt.ShouldEqual(new DecisionReceipt(
        DecisionReceiptOutcome.Accepted,
        "request-a",
        new("request-a", "someone", WorkflowNodeOutcomeStatus.Succeeded, "resumed", "{\"answer\":42}")));

    [Fact] void should_record_the_request_after_the_resolution() => Decision.Events.Take(2).Select(fact => fact.GetType())
        .SequenceEqual([typeof(WorkflowWaitResolved), typeof(WorkflowWaitResolvedByRequest)]).ShouldBeTrue();

    [Fact] void should_continue_down_the_chosen_outlet() => ScheduledNow.ShouldContainOnly(Root("next"));
}
