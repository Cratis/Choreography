// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Workflows.Runs.Coordination;
using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_cancelling;

public class and_the_first_job_cannot_be_read : given.a_run_with_two_running_wave_jobs
{
    Exception? _error;
    IEnumerable<WorkflowJobReference> _stopsBeforeRetry = [];

    void Establish() => Jobs.SetupSequence(jobs => jobs.Stop(FirstJob))
        .ReturnsAsync(Result.Failed(StopJobError.Unknown))
        .ReturnsAsync(Result.Success<StopJobError>());

    async Task Because()
    {
        _error = await Cratis.Specifications.Catch.Exception(() => Grain.Cancel("called off"));
        _stopsBeforeRetry = [.. RecordedStops];
        await Grain.Resume();
    }

    [Fact] void should_surface_the_failure() => _error.ShouldNotBeNull();
    [Fact] void should_not_record_the_failed_stop() => _stopsBeforeRetry.ShouldBeEmpty();
    [Fact] void should_retry_the_stop() => Jobs.Verify(jobs => jobs.Stop(FirstJob), Times.Exactly(2));
    [Fact] void should_record_both_stops_after_the_retry() => RecordedStops.ShouldContainOnly(CoordinatorDecision.JobFor(Key.Run, 1), CoordinatorDecision.JobFor(Key.Run, 2));
}
