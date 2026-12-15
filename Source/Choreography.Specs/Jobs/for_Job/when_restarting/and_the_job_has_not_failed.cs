// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

public class and_the_job_has_not_failed : given.a_job_left_running
{
    Cratis.Monads.Result<StartJobError> _restart;
    int _writesBefore;

    void Establish() => _writesBefore = Writes;
    async Task Because() => _restart = await _job.Restart();

    [Fact] void should_refuse_as_not_failed() => ((StartJobError)_restart).ShouldEqual(StartJobError.NotFailed);
    [Fact] void should_not_write() => Writes.ShouldEqual(_writesBefore);
}
