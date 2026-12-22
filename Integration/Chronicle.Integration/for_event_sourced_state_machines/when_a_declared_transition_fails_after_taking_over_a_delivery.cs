// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.Integration.Documents;
using Cratis.Choreography.Chronicle.Integration.Entries;
using Cratis.Choreography.Chronicle.StateMachines;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Metadata;
using Orleans.Storage;
using Orleans.TestingHost;

namespace Cratis.Choreography.Chronicle.Integration.for_event_sourced_state_machines;

[Collection(StateMachineClusterCollection.Name)]
public class when_a_declared_transition_fails_after_taking_over_a_delivery : Specification
{
    const string StateName = "StateMachineEntry";
    const string Tenant = "approvals";

    readonly string _documentId = Guid.NewGuid().ToString("N");
    readonly ApprovalLifecycle.ApprovalRun _run = new();
    TestCluster _cluster = null!;
    StateMachineKey _key = null!;
    RecordingRegistrations _registrations = null!;
    Exception? _firstError;
    Exception? _secondError;
    StateMachineEntryState _recorded = null!;

    void Establish()
    {
        _cluster = new TestClusterBuilder(1)
            .AddSiloBuilderConfigurator<ApprovalClusterConfigurator>()
            .AddClientBuilderConfigurator<ApprovalClusterConfigurator>()
            .Build();
        _cluster.Deploy();
        _key = new(EventContexts.EventStore, Tenant, _documentId);
        _registrations = RecordedEntryClusterFixture.RegistrationsOn(_cluster.Primary);
        ApprovalLifecycle.Runs[_key.ToString()] = _run;
        InMemoryReadModels.Instance.Set(Tenant, _documentId, new Document("Approval", Submitted: false));
    }

    async Task Because()
    {
        _run.FailingEntry = typeof(ApprovalLifecycle.Reviewed);
        _firstError = await Catch.Exception(() => _registrations.Deliver(new DocumentDrafted("Approval"), EventContexts.For<DocumentDrafted>(Tenant, _documentId, 1)));
        _run.FailingEntry = typeof(ApprovalLifecycle.Approved);
        _secondError = await Catch.Exception(Submit);
        _run.FailingEntry = null;
        await Submit();
        _recorded = (await ReadRecord()).State;
    }

    async Task Destroy()
    {
        try
        {
            ApprovalLifecycle.Runs.TryRemove(_key.ToString(), out _);
            var record = await ReadRecord();
            if (record.RecordExists)
            {
                await Storage().ClearStateAsync(StateName, RecordId(), record);
            }
        }
        finally
        {
            await _cluster.StopAllSilosAsync();
            await _cluster.DisposeAsync();
        }
    }

    [Fact] void should_fail_both_deliveries_before_the_retry()
    {
        _firstError.ShouldNotBeNull();
        _secondError.ShouldNotBeNull();
    }

    [Fact] void should_enter_each_state_once() => _run.Entered.ToArray().ShouldEqual(["Received", "Reviewed", "Approved"]);
    [Fact] void should_record_the_target_state() => _recorded.State.ShouldEqual(typeof(ApprovalLifecycle.Approved).FullName);
    [Fact] void should_record_the_delivery_that_caused_it() => _recorded.EventSequenceNumber.ShouldEqual(2L);
    [Fact] void should_finish_the_delivery() => _recorded.DeliveryFinished.ShouldBeTrue();

    IGrainStorage Storage() => RecordedEntryClusterFixture.Services(_cluster.Primary)
        .GetRequiredKeyedService<IGrainStorage>(WellKnownGrainStorageProviders.StateMachineEntries);

    GrainId RecordId() => GrainId.Create(
        "cratis-choreography-state-machine-entry",
        $"{RecordedEntryClusterFixture.Services(_cluster.Primary).GetRequiredService<GrainTypeResolver>().GetGrainType(typeof(ApprovalLifecycle))}/{_key}");

    Task Submit() => _registrations.Deliver(new DocumentSubmitted(), EventContexts.For<DocumentSubmitted>(Tenant, _documentId, 2));

    async Task<GrainState<StateMachineEntryState>> ReadRecord()
    {
        var record = new GrainState<StateMachineEntryState>(new());
        await Storage().ReadStateAsync(StateName, RecordId(), record);
        return record;
    }
}
