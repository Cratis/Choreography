// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_resolving_a_wait_with_a_request;

public class and_the_wait_is_unknown : given.a_run
{
    DecisionReceipt _receipt = null!;
    int _appendsBefore;

    async Task Establish()
    {
        await Grain.Admit(Definition, Trigger);
        _appendsBefore = Appends;
    }

    async Task Because() => _receipt = await Receipts.ResolveWait("unknown", "resumed", "{}", "operator", "request-a");

    [Fact] void should_refuse_without_a_winner() => _receipt.ShouldEqual(new DecisionReceipt(DecisionReceiptOutcome.Refused, "request-a", null));
    [Fact] void should_not_append_to_the_journal() => Appends.ShouldEqual(_appendsBefore);
}
