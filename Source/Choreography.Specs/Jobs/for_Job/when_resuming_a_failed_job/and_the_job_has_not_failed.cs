// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class and_the_job_has_not_failed : given.the_job
{
    Result<ResumeJobSuccess, ResumeJobError> _result;
    int _writesBefore;

    void Establish() => _writesBefore = Writes;

    async Task Because() => _result = await _job.ResumeFailed();

    [Fact] void should_refuse_to_resume() => _result.AsT1.AsT0.ShouldEqual(CannotResumeJobError.NotFailed);
    [Fact] void should_not_write() => Writes.ShouldEqual(_writesBefore);
}
