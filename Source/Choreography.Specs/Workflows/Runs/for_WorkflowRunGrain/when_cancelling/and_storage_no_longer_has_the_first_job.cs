// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Workflows.Runs.Coordination;
using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_cancelling;

public class and_storage_no_longer_has_the_first_job : given.a_run_with_two_running_wave_jobs
{
    Exception? _error;

    void Establish() => Jobs.Setup(jobs => jobs.Stop(FirstJob)).ReturnsAsync(Result.Failed(StopJobError.JobNotFound));

    async Task Because() => _error = await Cratis.Specifications.Catch.Exception(() => Grain.Cancel("called off"));

    [Fact] void should_not_fail() => _error.ShouldBeNull();
    [Fact] void should_stop_the_later_job() => Jobs.Verify(jobs => jobs.Stop(SecondJob), Times.Once());
    [Fact] void should_record_both_stops() => RecordedStops.ShouldContainOnly(CoordinatorDecision.JobFor(Key.Run, 1), CoordinatorDecision.JobFor(Key.Run, 2));
    [Fact] void should_remove_the_run_from_the_active_runs() => Index.Verify(index => index.Remove(Key.Run), Times.Once());
}
