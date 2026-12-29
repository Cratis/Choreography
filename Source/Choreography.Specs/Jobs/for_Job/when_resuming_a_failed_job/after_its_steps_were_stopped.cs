// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_resuming_a_failed_job;

public class after_its_steps_were_stopped : given.a_running_job_with_two_steps
{
    readonly List<long?> _firstStartedIn = [];
    readonly List<long?> _secondStartedIn = [];
    long _stoppedGeneration;
    Result<ResumeJobSuccess, ResumeJobError> _result;

    async Task Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.Failed });
        _first.Setup(_ => _.Drain(It.IsAny<long>(), It.IsAny<TimeSpan>())).Returns((long generation, TimeSpan _) =>
        {
            _stoppedGeneration = generation;
            StoredJobStep(_firstId).Status = JobStepStatus.Stopped;
            return Task.FromResult(new JobStepDrainResult(true, JobStepStatus.Stopped, Stopped));
        });
        DoesNotDrain(_second);
        await _job.Stop();
        RecordStarts(_first, _firstStartedIn);
        RecordStarts(_second, _secondStartedIn);
    }

    async Task Because()
    {
        _result = await _job.ResumeFailed();
        await ReportStopOfTheStoppedGeneration(_firstId);
        await ReportStopOfTheStoppedGeneration(_secondId);
        await _silo.TimerRegistry.FireAllAsync();
    }

    [Fact] void should_resume() => _result.IsSuccess.ShouldBeTrue();
    [Fact] void should_start_the_stopped_step_in_a_later_generation() => (_firstStartedIn[0] > _stoppedGeneration).ShouldBeTrue();
    [Fact] void should_start_the_step_that_is_still_stopping_in_a_later_generation() => (_secondStartedIn[0] > _stoppedGeneration).ShouldBeTrue();
    [Fact] void should_start_each_step_again_once_its_old_stop_is_reported() => (_firstStartedIn.Count, _secondStartedIn.Count).ShouldEqual((2, 2));
    [Fact] void should_not_count_the_old_stops() => _job.CurrentState.Progress.StoppedSteps.ShouldEqual(0);
    [Fact] void should_keep_running() => _job.CurrentState.Status.ShouldEqual(JobStatus.Running);

    static void RecordStarts(Mock<given.ISomeJobStep> step, List<long?> startedIn) =>
        step.Setup(_ => _.Start(It.IsAny<GrainId>())).Returns(() =>
        {
            startedIn.Add(RequestContext.Get("Cratis.Choreography.Jobs.Generation") as long?);
            return Task.FromResult(Result.Failed(StartJobStepError.AlreadyStarted));
        });

    async Task ReportStopOfTheStoppedGeneration(JobStepId stepId)
    {
        using var generation = JobExecutionGeneration.Report(_stoppedGeneration);
        await _job.OnStepStopped(stepId, Stopped);
    }
}
