// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class after_its_unfinished_step_was_stopped : given.a_running_job_with_steps
{
    int _startsOfTheCompletedStep;
    int _startsOfTheStoppedStep;

    async Task Establish()
    {
        await Succeed(0);
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.Failed });
        for (var step = 1; step < _stepIds.Count; step++)
        {
            StoredJobStep(_stepIds[step]).Status = JobStepStatus.Stopped;
        }
        _startsOfTheCompletedStep = StartsOf(0);
        _startsOfTheStoppedStep = StartsOf(1);
    }

    Task Because() => _job.ResumeFailed();

    [Fact] void should_not_start_the_completed_step_again() => StartsOf(0).ShouldEqual(_startsOfTheCompletedStep);
    [Fact] void should_start_the_stopped_step_again() => StartsOf(1).ShouldEqual(_startsOfTheStoppedStep + 1);
    [Fact] void should_keep_the_completed_step_counted_once() => _job.CurrentState.Progress.SuccessfulSteps.ShouldEqual(1);
}
