// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_JobStep.when_draining;

public class and_the_in_flight_journal_write_finishes_before_the_deadline : given.a_step_with_its_failure_journal_write_in_flight
{
    JobStepDrainResult _drained;

    async Task Because()
    {
        var drain = _jobStep.Drain(1, TimeSpan.FromSeconds(2));

        try
        {
            await drain.WaitAsync(TimeSpan.FromMilliseconds(100));
        }
        catch (TimeoutException)
        {
            // Keep the write in flight across the stop claim, but release it before the drain deadline.
        }
        _allowJournalWrite.TrySetResult();
        _drained = await drain.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    void should_drain_the_failure_without_waiting_for_the_parent()
    {
        _drained.Drained.ShouldBeTrue();
        _drained.Status.ShouldEqual(JobStepStatus.CompletedWithFailure);
    }
}
