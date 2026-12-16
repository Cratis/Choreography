// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage.Jobs;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_the_completion_evidence_read_times_out : given.a_running_job_with_steps
{
    JobStatus _statusAfterTimeout;

    protected override IJobStepEvidenceStorage CreateEvidenceStore()
    {
        var store = Substitute.For<IJobStepEvidenceStorage>();
        store.RecordPlan(Arg.Any<JobId>(), Arg.Any<Guid>(), Arg.Any<IReadOnlyCollection<(JobStepId Id, JobStepStage Stage)>>())
            .Returns(Task.FromResult(Catch.Success()));
        return store;
    }

    void Establish()
    {
        CountStepsInStorage();
        IReadOnlyList<JobStepEvidenceCount> counts = [new(JobStepStage.First, NumberOfSteps, NumberOfSteps)];
        var read = Task.FromResult(Catch.Success(counts));
        var timedOut = Task.FromException<Cratis.Monads.Catch<IReadOnlyList<JobStepEvidenceCount>>>(new TimeoutException());
        _evidenceStore!.Count(_jobId, _job.CurrentState.ExecutionId!.Value).Returns(read, timedOut, read);
    }

    async Task Because()
    {
        await _silo.TimerRegistry.FireAllAsync();
        _statusAfterTimeout = _job.CurrentState.Status;
        await _silo.TimerRegistry.FireAllAsync();
    }

    [Fact] void should_still_be_running_after_the_timeout() => _statusAfterTimeout.ShouldEqual(JobStatus.Running);
    [Fact] void should_complete_on_a_later_tick() => _job.CurrentState.Status.ShouldEqual(JobStatus.CompletedSuccessfully);
}
