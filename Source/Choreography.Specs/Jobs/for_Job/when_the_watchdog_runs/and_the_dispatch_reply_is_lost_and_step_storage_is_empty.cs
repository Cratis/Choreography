// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class and_the_dispatch_reply_is_lost_and_step_storage_is_empty : given.a_job_with_a_throwing_resume_start
{
    readonly IJobStepDispatchStorage _store = new JobStepDispatchStorage();
    readonly Guid _execution = Guid.NewGuid();
    JobStepDispatchRecord? _dispatch;

    protected override IJobStepDispatchStorage CreateDispatchStore() => _store;

    async Task Establish()
    {
        _job.CurrentState.ExecutionId = _execution;
        _job.CurrentState.UsesStepDispatchJournal = true;
        _job.Window = 1;
        _job.RetryWhen = (_, _, _) => true;
        _ = await _job.Resume();
        _storedJobStepStates.Clear();
        ReadAnswersFromStoredSteps();
        CountStepsInStorage();
    }

    async Task Because()
    {
        await _job.RunWatchdog();
        _dispatch = (await _store.ReadStep(_jobId, _execution, _stepIds[0])).AsT0;
    }

    [Fact]
    void should_keep_the_same_attempt_without_a_failed_start_or_retry()
    {
        _dispatch.ShouldEqual(new JobStepDispatchRecord(_stepIds[0], 1, false, null, null, false));
        _job.CurrentState.Progress.FailedSteps.ShouldEqual(0);
        _job.CurrentState.Status.ShouldEqual(JobStatus.Running);
        _steps[0].Verify(step => step.Start(It.IsAny<GrainId>()), Times.AtLeast(2));
        _steps[0].Verify(step => step.Retry(It.IsAny<GrainId>(), It.IsAny<int>()), Times.Never());
    }
}
