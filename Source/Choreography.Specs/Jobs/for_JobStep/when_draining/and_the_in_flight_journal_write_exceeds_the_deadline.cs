// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace Cratis.Choreography.Jobs.for_JobStep.when_draining;

public class and_the_in_flight_journal_write_exceeds_the_deadline : given.a_step_with_its_failure_journal_write_in_flight
{
    static readonly TimeSpan _budget = TimeSpan.FromMilliseconds(300);
    JobStepDrainResult _drained;
    TimeSpan _waited;

    async Task Because()
    {
        var elapsed = Stopwatch.StartNew();
        _drained = await _jobStep.Drain(1, _budget).WaitAsync(TimeSpan.FromSeconds(2));
        _waited = elapsed.Elapsed;
    }

    [Fact]
    void should_time_out_only_after_the_budget_is_used()
    {
        _drained.Drained.ShouldBeFalse();
        (_waited >= _budget - TimeSpan.FromMilliseconds(10)).ShouldBeTrue();
    }
}
