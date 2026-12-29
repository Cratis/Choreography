// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Workflows.Runs.Coordination;
using Cratis.Monads;

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_resuming;

public class after_a_stop_that_failed : given.a_run_with_two_running_wave_jobs
{
    async Task Establish()
    {
        RunningJobs.Stop(FirstJob).Returns(Result.Failed(StopJobError.Unknown), Result.Success<StopJobError>());
        await Cratis.Specifications.Catch.Exception(() => Grain.Cancel("called off"));
    }

    async Task Because() => await Grain.Resume();

    [Fact] void should_retry_the_stop() => RunningJobs.Received(2).Stop(FirstJob);
    [Fact] void should_record_both_stops() => RecordedStops.ShouldContainOnly(CoordinatorDecision.JobFor(Key.Run, 1), CoordinatorDecision.JobFor(Key.Run, 2));
}
