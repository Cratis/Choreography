// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_reading_a_recorded_decision;

public class of_a_reconciled_execution : given.a_run
{
    readonly NodeExecutionKey _execution = NodeExecutionKey.RootOf("action");
    DecisionReceipt _receipt = null!;
    RecordedDecision? _decision;
    int _appendsBefore;

    async Task Establish()
    {
        await Grain.Admit(Definition, Trigger);
        await Grain.CompleteNode(_execution, WorkflowAttempt.First, WorkflowNodeOutcome.Ambiguous("unknown"));
        _receipt = await Receipts.Reconcile(_execution, WorkflowNodeOutcome.Succeeded("next"), "operator", "request-a");
        _appendsBefore = Appends;
    }

    async Task Because() => _decision = await Receipts.GetExecutionDecision(_execution);

    [Fact] void should_return_the_recorded_winner() => _decision.ShouldEqual(_receipt.Winner);
    [Fact] void should_not_append_to_the_journal() => Appends.ShouldEqual(_appendsBefore);
}
