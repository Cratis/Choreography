// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_running_with_a_window;

public class and_many_steps_are_waiting : for_Job.given.a_running_job_with_steps
{
    const int WindowSize = 8;
    const int SampleSize = 16;
    const int LargeBacklog = 512;
    const int SmallBacklog = 64;
    long _largeBacklogBytesPerOutcome;
    long _smallBacklogBytesPerOutcome;

    protected override int NumberOfSteps => LargeBacklog + WindowSize;

    protected override int? Window => WindowSize;

    async Task Because()
    {
        var completed = 0;
        for (; completed < WindowSize; completed++)
        {
            await Succeed(completed);
        }
        _largeBacklogBytesPerOutcome = MeasureOutcomes(completed);

        // Only the waiting depth changes: every measured outcome replaces exactly one active step.
        for (completed += SampleSize; completed < NumberOfSteps - SmallBacklog; completed++)
        {
            await Succeed(completed);
        }
        _smallBacklogBytesPerOutcome = MeasureOutcomes(completed);
    }

    [Fact]
    void should_not_allocate_in_proportion_to_the_waiting_backlog()
    {
        var measurement = $"Allocated bytes per outcome with {LargeBacklog} and {SmallBacklog} remaining steps: {_largeBacklogBytesPerOutcome} and {_smallBacklogBytesPerOutcome}.";
        TestContext.Current.TestOutputHelper?.WriteLine(measurement);
        Assert.True(_largeBacklogBytesPerOutcome <= _smallBacklogBytesPerOutcome + 4096, measurement);
    }

    long MeasureOutcomes(int first)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = first; index < first + SampleSize; index++)
        {
            // The in-memory collaborators complete inline. Thread-local allocation excludes other specs.
            Succeed(index).IsCompletedSuccessfully.ShouldBeTrue();
        }
        var bytesPerOutcome = (GC.GetAllocatedBytesForCurrentThread() - before) / SampleSize;
        Started.ShouldEqual(first + SampleSize + WindowSize);
        return bytesPerOutcome;
    }
}
