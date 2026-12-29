// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Workflows.Runs.Coordination;
using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_resuming;

public class after_a_stop_that_failed : given.a_run_with_two_running_wave_jobs
{
    async Task Establish()
    {
        Jobs.Setup(jobs => jobs.Stop(FirstJob)).ReturnsAsync(Result.Failed(StopJobError.Unknown));
        await Cratis.Specifications.Catch.Exception(() => Grain.Cancel("called off"));
        Jobs.Setup(jobs => jobs.Stop(FirstJob)).ReturnsAsync(Result.Success<StopJobError>());
    }

    async Task Because() => await Grain.Resume();

    [Fact] void should_retry_the_stop() => Jobs.Verify(jobs => jobs.Stop(FirstJob), Times.Exactly(2));
    [Fact] void should_record_both_stops() => RecordedStops.ShouldContainOnly(CoordinatorDecision.JobFor(Key.Run, 1), CoordinatorDecision.JobFor(Key.Run, 2));
}
