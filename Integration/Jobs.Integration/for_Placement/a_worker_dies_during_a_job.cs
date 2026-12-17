// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.Integration.Placement;

namespace Cratis.Choreography.Jobs.Integration.for_Placement;

[Collection(JobsClusterCollection.Name)]
public class a_worker_dies_during_a_job : Specification
{
    PlacementClusterFixture _fixture;
    JobState _state;
    SiloAddress _controllerBefore;
    SiloAddress _controllerAfter;
    HashSet<JobStepId> _originalSteps;
    List<(SiloAddress Silo, JobStepId Step)> _entriesAfterTheDeath;
    SiloAddress _remainingWorker;

    void Establish() => _fixture = new(new Dictionary<string, SiloPlan>
    {
        ["Primary"] = new(SiloPlan.ControllerRole, 1),
        ["Secondary_1"] = new(SiloPlan.ControllerRole, 2),
        ["Secondary_2"] = new(SiloPlan.WorkerRole, 2, MaxParallelSteps: 2),
        ["Secondary_3"] = new(SiloPlan.WorkerRole, 1)
    });

    async Task Because()
    {
        await _fixture.WaitUntilMetadataIsVisible();
        var job = await _fixture.Start(2);
        var originalWorker = _fixture.AddressOf("Secondary_2");
        _remainingWorker = _fixture.AddressOf("Secondary_3");
        await _fixture.Eventually(() => _fixture.Signals.Entries.Count(entry => entry.Silo.Equals(originalWorker)) == 2);
        _originalSteps = _fixture.Signals.Entries.Select(entry => entry.Step).ToHashSet();
        _controllerBefore = await job.Silo();
        await _fixture.Kill("Secondary_2");
        await _fixture.Eventually(() => _fixture.Signals.Entries.Any(entry =>
            entry.Silo.Equals(_remainingWorker) && _originalSteps.Contains(entry.Step)));
        _fixture.Signals.ReleaseAll();
        _state = await _fixture.InspectWhenCompleted(job);
        _controllerAfter = await job.Silo();
        _entriesAfterTheDeath = _fixture.Signals.Entries.Skip(_originalSteps.Count).ToList();
    }

    [Fact]
    void should_move_each_step_once_to_the_remaining_worker()
    {
        _entriesAfterTheDeath.Count.ShouldEqual(_originalSteps.Count);
        _entriesAfterTheDeath.TrueForAll(entry => entry.Silo.Equals(_remainingWorker)).ShouldBeTrue();
        _originalSteps.SetEquals(_entriesAfterTheDeath.Select(entry => entry.Step)).ShouldBeTrue();
    }

    [Fact] void should_keep_the_job_on_its_controller() => _controllerAfter.ShouldEqual(_controllerBefore);
    [Fact] void should_complete_the_job() => _state.Status.ShouldEqual(JobStatus.CompletedSuccessfully);

    void Destroy() => _fixture.Dispose();
}
