// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.Integration.Documents;
using Cratis.Choreography.Chronicle.Integration.Entries;
using Cratis.Choreography.Chronicle.StateMachines;
using Orleans.TestingHost;

namespace Cratis.Choreography.Chronicle.Integration.for_event_sourced_state_machines;

[Collection(StateMachineClusterCollection.Name)]
public class when_a_recorded_entry_moves_to_another_silo : Specification
{
    const string Tenant = "entries";
    const ulong SubmitNumber = 5;

    readonly string _documentId = Guid.NewGuid().ToString("N");
    RecordedEntryClusterFixture _fixture = null!;
    StateMachineKey _key = null!;
    SiloHandle _machineHost = null!;
    SiloHandle _storageHost = null!;
    bool _recordedSubmitNumber;
    bool _activatedAgain;
    bool _startedOnTheSiloThatStopped;
    string?[] _keysAfterReactivation = [];
    string?[] _keysAfterFailover = [];

    async Task Establish()
    {
        _fixture = new();
        _key = new(EventContexts.EventStore, Tenant, _documentId);

        // Memory storage has one shard in this cluster. Activate it before placing the machine on the other silo.
        var primary = _fixture.Cluster.Primary;
        var secondary = _fixture.Cluster.SecondarySilos[0];
        await RecordedEntryClusterFixture.EntriesFor(primary, _key).Read();
        var storageSilo = (await Statistics()).Single(grain => grain.GrainType.Contains("memorystoragegrain", StringComparison.OrdinalIgnoreCase)).SiloAddress;
        (_storageHost, _machineHost) = primary.SiloAddress.Equals(storageSilo) ? (primary, secondary) : (secondary, primary);
        InMemoryReadModels.Instance.Set(Tenant, _documentId, new Document("Recorded document", Submitted: true));
    }

    async Task Because()
    {
        var registrations = RecordedEntryClusterFixture.RegistrationsOn(_machineHost);
        await registrations.Deliver(new DocumentSubmitted(), EventContexts.For<DocumentSubmitted>(Tenant, _documentId, SubmitNumber));
        var entries = RecordedEntryClusterFixture.EntriesFor(_machineHost, _key);
        await entries.Read();
        _recordedSubmitNumber = entries.Covers((long)SubmitNumber) && !entries.Covers((long)SubmitNumber + 1);

        var document = RecordedEntryClusterFixture.DocumentOn(_machineHost, _key);
        await document.Deactivate();
        await registrations.Deliver(new DocumentDrafted("Recorded document"), EventContexts.For<DocumentDrafted>(Tenant, _documentId, 6));
        _activatedAgain = await document.GetModelChanges() == 1;
        _keysAfterReactivation = [.. RecordedDocumentLifecycle.EntryKeys[_key.ToString()]];
        var id = RecordedEntryClusterFixture.DocumentId(_machineHost, _key);
        _startedOnTheSiloThatStopped = (await Statistics()).Any(grain => grain.GrainId.Equals(id) && grain.SiloAddress.Equals(_machineHost.SiloAddress));

        await _fixture.Cluster.StopSiloAsync(_machineHost);
        await RecordedEntryClusterFixture.RegistrationsOn(_storageHost).Deliver(
            new DocumentDrafted("Recorded document"), EventContexts.For<DocumentDrafted>(Tenant, _documentId, 7));
        _keysAfterFailover = [.. RecordedDocumentLifecycle.EntryKeys[_key.ToString()]];
    }

    void Destroy()
    {
        RecordedDocumentLifecycle.EntryKeys.TryRemove(_key.ToString(), out _);
        _fixture.Dispose();
    }

    [Fact]
    void should_record_the_delivered_entry_and_resume_it_after_deactivation_and_failover()
    {
        _recordedSubmitNumber.ShouldBeTrue();
        _activatedAgain.ShouldBeTrue();
        _keysAfterReactivation.Length.ShouldEqual(1);
        _startedOnTheSiloThatStopped.ShouldBeTrue();
        _keysAfterFailover.Length.ShouldEqual(1);
    }

    Task<DetailedGrainStatistic[]> Statistics() => _fixture.Cluster.GrainFactory.GetGrain<IManagementGrain>(0).GetDetailedGrainStatistics();
}
