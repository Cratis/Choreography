// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class and_retention_won : given.a_job_left_running
{
    readonly Guid _execution = Guid.NewGuid();
    int _writesBefore;

    void Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.ExecutionId = _execution;
        _writesBefore = Writes;
        _jobStorage.TryReopen(_jobId, _execution, JobStatus.Failed, Arg.Is<given.SomeJobState>(state => state.Status == JobStatus.Running && state.ExecutionId == _execution))
            .Returns(Task.FromResult(Cratis.Monads.Catch.Success(false)));
    }

    async Task Because() => _result = await _job.ResumeFailed();

    [Fact] void should_refuse_to_resume() => _result.AsT1.AsT0.ShouldEqual(CannotResumeJobError.JobCannotBeResumed);
    [Fact] void should_keep_failed_status() => _job.CurrentState.Status.ShouldEqual(JobStatus.Failed);
    [Fact] void should_not_write() => Writes.ShouldEqual(_writesBefore);
    [Fact] void should_not_start_the_unfinished_step() => _unfinished.Verify(step => step.Start(It.IsAny<GrainId>()), Times.Never);
}
