// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

public class and_the_failed_job_had_started_its_steps : given.a_job_left_running
{
    Cratis.Monads.Result<StartJobError> _restart;
    int _writesBefore;

    void Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _writesBefore = Writes;
    }

    async Task Because() => _restart = await _job.Restart();

    [Fact] void should_refuse_as_steps_may_have_run() => ((StartJobError)_restart).ShouldEqual(StartJobError.StepsMayHaveRun);
    [Fact] void should_keep_the_steps() => StoredJobStep(_unfinishedId).Status.ShouldEqual(JobStepStatus.Running);
    [Fact] void should_not_write() => Writes.ShouldEqual(_writesBefore);
}
