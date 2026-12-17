// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_starting;

public class and_measuring_dispatch_journal_writes : given.the_job
{
    const int StepCount = 50;
    readonly IJobStepDispatchStorage _store = Substitute.For<IJobStepDispatchStorage>();
    readonly IJobStepDispatchStorage _journal = new JobStepDispatchStorage();
    Result<StartJobError> _started;

    protected override IJobStepDispatchStorage CreateDispatchStore() => _store;

    void Establish()
    {
        for (var index = 0; index < StepCount; index++)
        {
            var step = AddJobStep(JobStepId.New());
            step.Setup(_ => _.Start(It.IsAny<GrainId>())).ReturnsAsync(StartJobStepError.AlreadyStarted);
        }
        _job.BeforeDispatching = _ =>
        {
            // Run the same start path as a cluster whose manifest supports the journal.
            _job.CurrentState.UsesStepDispatchJournal = true;
            return Task.CompletedTask;
        };
        _store.SetActiveExecution(_jobId, Arg.Any<Guid>()).Returns(call => _journal.SetActiveExecution(_jobId, call.Arg<Guid>()));
        _store.RecordDispatch(_jobId, Arg.Any<Guid>(), Arg.Any<JobStepId>(), 1, 0).Returns(call =>
            _journal.RecordDispatch(_jobId, call.Arg<Guid>(), call.Arg<JobStepId>(), 1));
        _store.RecordConfirmed(_jobId, Arg.Any<Guid>(), Arg.Any<JobStepId>(), 1).Returns(call =>
            _journal.RecordConfirmed(_jobId, call.Arg<Guid>(), call.Arg<JobStepId>(), 1));
    }

    async Task Because() => _started = await _job.Start(new());

    [Fact]
    void should_write_one_intent_and_one_confirmation_for_each_dispatched_step()
    {
        _started.ShouldEqual(Result<StartJobError>.Success());
        var intents = _store.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IJobStepDispatchStorage.RecordDispatch));
        var confirmations = _store.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IJobStepDispatchStorage.RecordConfirmed));
        var activations = _store.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IJobStepDispatchStorage.SetActiveExecution));
        TestContext.Current.TestOutputHelper?.WriteLine($"{StepCount} steps: {activations} active execution markers, {intents} dispatch intents, {confirmations} confirmations, {Writes} full job writes.");
        activations.ShouldEqual(1);
        intents.ShouldEqual(StepCount);
        confirmations.ShouldEqual(StepCount);
    }
}
