// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_activating;

public class with_a_pending_drain_and_a_step_in_retry_backoff : given.a_cold_job_with_a_step_in_retry_backoff
{
    async Task Establish()
    {
        // The old activation was lost just after the drain request became durable.
        _job.RejectWrite = state => state.DrainPending;
        _job.PersistBeforeFailingWrite = true;
        (await Catch.Exception(() => _job.StopAndDrain(TimeSpan.FromSeconds(5)))).ShouldNotBeNull();
        await ActivateFrom(_job.WrittenStates[^1]);
        DrainsAs(_second, _secondId, JobStepStatus.Stopped, Stopped);
    }

    Task Because() => _silo.TimerRegistry.FireAllAsync();

    [Fact]
    void should_finish_the_pending_drain_without_running_the_step_again()
    {
        _job.CurrentState.DrainPending.ShouldBeFalse();
        _job.CurrentState.Progress.FailedSteps.ShouldEqual(1);
        _job.StoppedCount.ShouldEqual(1);
        _first.Verify(step => step.Start(It.IsAny<GrainId>()), Times.Never);
        _first.Verify(step => step.Retry(It.IsAny<GrainId>(), It.IsAny<int>()), Times.Never);
    }
}
