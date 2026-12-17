// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reflection;
using Cratis.Choreography.Jobs.Stages;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Choreography.Workers;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_JobStep.when_starting;

public class and_a_prepared_step_refuses_dispatch : given.a_job_step_left_scheduled_by_a_dead_process
{
    readonly Guid _execution = Guid.NewGuid();
    readonly IJobStepDispatchStorage _journal = new JobStepDispatchStorage();
    Result<StartJobStepError> _result;
    JobStepDispatchRecord? _record;

    async Task Establish()
    {
        _persistedState.Status = JobStepStatus.Unknown;
        var storage = Substitute.For<IJobsStorage>();
        storage.GetFor("event-store", "namespace").Returns(new JobsStorage(Substitute.For<IJobStorage>(), Substitute.For<IJobStepStorage>())
        {
            StepDispatch = _journal
        });
        _silo.ServiceProvider.AddService(storage);
        _silo.ServiceProvider.AddService(Serialization.CratisJsonSerializer.CreateSerializerOptions());
        using (JobExecutionStamp.Carry(_execution))
        {
            (await _jobStep.Prepare(new given.SomeRequest(), JobStepStage.First)).IsSuccess.ShouldBeTrue();
        }
        (await _journal.SetActiveExecution(_jobId, _execution)).AsT0.ShouldBeTrue();
        (await _journal.RecordDispatch(_jobId, _execution, _jobStepId, 1)).AsT0.ShouldBeTrue();

        // The worker positively refuses to enqueue a second task; this is not a timed-out dispatch.
        typeof(GrainWithBackgroundTask<given.SomeRequest, JobStepResult>)
            .GetField("_task", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(_jobStep, Task.CompletedTask);
    }

    async Task Because()
    {
        using (new JobStepDispatchIdentity(_execution, 1).Carry())
        {
            _result = await _jobStep.Start(GrainId.Create("job", _jobId.ToString()));
        }
        _record = (await _journal.ReadStep(_jobId, _execution, _jobStepId)).AsT0;
    }

    [Fact]
    void should_record_not_launched_only_for_the_confirmed_refusal()
    {
        _result.AsT1.ShouldEqual(StartJobStepError.Unknown);
        _record!.Outcome.ShouldEqual(JobStepDispatchOutcome.NotLaunched);
        _jobStep.WorkEntered.Task.IsCompleted.ShouldBeFalse();
    }

    void Destroy() => _jobStep.Dispose();
}
