// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Workflows.Runs.for_WorkflowRunGrain.when_cancelling;

public class and_the_first_job_cannot_be_read : given.a_run_with_two_running_wave_jobs
{
    Exception? _error;

    void Establish() => Jobs.Setup(jobs => jobs.Stop(FirstJob)).ReturnsAsync(Result.Failed(StopJobError.Unknown));

    async Task Because() => _error = await Cratis.Specifications.Catch.Exception(() => Grain.Cancel("called off"));

    [Fact] void should_surface_the_failure() => _error.ShouldNotBeNull();
    [Fact] void should_not_record_the_failed_stop() => RecordedStops.ShouldBeEmpty();
}
