// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Choreography.Storage.Specs.Jobs.given;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs;

public class for_JobStepEvidenceStorage : step_evidence_contract
{
    readonly string _databaseName = $"choreography-evidence-specs-{Guid.NewGuid():N}";
    MongoClient? _client;
    IJobStepEvidenceStorage? _evidence;

    protected override IJobStepEvidenceStorage Evidence => _evidence ??= Create();

    Task Because() => Exercise();

    [Fact] void should_count_the_planned_steps_with_no_successes() => CountPlannedAndNoSuccessesAfterPlanning();
    [Fact] void should_count_only_the_succeeded_planned_step() => CountOnlyTheSucceededPlannedStep();
    [Fact] void should_read_only_the_exact_job_execution_and_step_marker() => ReadOnlyTheExactJobExecutionAndStepMarker();
    [Fact] void should_not_reset_a_success_when_planned_again() => KeepSucceededStepsWhenPlannedAgain();
    [Fact] void should_count_nothing_for_an_unknown_execution() => CountNothingForAnUnknownExecution();
    [Fact] void should_remove_only_the_evidence_of_the_execution() => RemoveOnlyTheEvidenceOfTheExecution();
    [Fact] void should_remove_every_execution_of_the_job() => RemoveEveryExecutionOfTheJob();

    async Task Destroy()
    {
        if (_client is not null)
        {
            await _client.DropDatabaseAsync(_databaseName);
            _client.Dispose();
        }
    }

    IJobStepEvidenceStorage Create()
    {
        ConventionPacks.EnsureRegistered();
        BsonSerializer.TryRegisterSerializer(new GuidSerializer(GuidRepresentation.Standard));
        var port = int.TryParse(Environment.GetEnvironmentVariable("CRATIS_CHOREOGRAPHY_SPECS_MONGO_PORT"), out var localPort) ? localPort : 27017;
        _client = new(new MongoClientSettings { Server = new("127.0.0.1", port), ServerSelectionTimeout = TimeSpan.FromSeconds(5) });
        return new JobStepEvidenceStorage(_client.GetDatabase(_databaseName), TransientRetry.Default);
    }
}
