// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_reading_a_recorded_decision;

public class of_an_undecided_wait : given.a_run
{
    RecordedDecision? _decision;
    int _appendsBefore;

    async Task Establish()
    {
        await Grain.Admit(Definition, Trigger);
        _appendsBefore = Appends;
    }

    async Task Because() => _decision = await Receipts.GetWaitDecision("unknown");

    [Fact] void should_have_no_decision() => _decision.ShouldBeNull();
    [Fact] void should_not_append_to_the_journal() => Appends.ShouldEqual(_appendsBefore);
}
