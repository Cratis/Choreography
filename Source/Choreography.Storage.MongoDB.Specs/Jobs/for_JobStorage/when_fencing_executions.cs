// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage.given;
using Cratis.Choreography.Storage.Specs.Jobs.given;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage;

public class when_fencing_executions : execution_fencing
{
    readonly string _databaseName = $"choreography-fencing-specs-{Guid.NewGuid():N}";
    MongoClient? _client;
    JobsStorage? _storage;

    protected override JobsStorage Storage => _storage ??= CreateStorage();

    Task Because() => ExerciseFences();

    [Fact] void should_reload_and_replace_only_the_matching_failed_execution() => ReloadAndReplaceOnlyTheMatchingFailedExecution();
    [Fact] void should_persist_the_replacement_execution() => PersistTheReplacementExecution();
    [Fact] void should_not_create_a_missing_job() => NotCreateAMissingJob();
    [Fact] void should_remove_only_the_matching_terminal_execution_older_than_the_cutoff() => RemoveOnlyTheMatchingTerminalExecutionOlderThanTheCutoff();
    [Fact] void should_count_steps_that_may_belong_to_the_execution_being_restarted() => CountStepsThatMayBelongToTheExecutionBeingRestarted();
    [Fact] void should_leave_the_replacement_and_unstamped_steps() => LeaveTheReplacementAndUnstampedSteps();
    [Fact] void should_find_step_owners_for_orphan_cleanup() => FindStepOwnersForOrphanCleanup();
    [Fact] Task should_remove_only_the_observed_terminal_checkpoint() => RemoveOnlyTheObservedTerminalCheckpoint();
    [Fact] Task should_page_over_terminal_metadata_for_unknown_types() => ReadTerminalMetadataWithinTheSweep();
    [Fact] Task should_fence_window_failure_and_removal_across_resume() => FenceWindowFailureAndRemovalAcrossResume();
    [Fact] Task should_read_legacy_failure_without_reason_code() => ReadLegacyFailureWithoutReasonCode(RemoveReasonCodeField);
    [Fact] Task should_remove_only_unstamped_steps_for_the_job() => RemoveOnlyUnstampedStepsForTheJob();
    [Fact] Task should_remove_only_captured_steps_that_are_still_unstamped() => RemoveOnlyCapturedUnstampedSteps(UnsetFailedStepStamp);

    async Task Destroy()
    {
        if (_client is not null)
        {
            await _client.DropDatabaseAsync(_databaseName);
            _client.Dispose();
        }
    }

    async Task RemoveReasonCodeField(JobId id)
    {
        var rows = _client!.GetDatabase(_databaseName).GetCollection<BsonDocument>(WellKnownCollectionNames.Jobs);
        var result = await rows.UpdateOneAsync(
            new BsonDocument("_id", new BsonBinaryData(id.Value, GuidRepresentation.Standard)),
            Builders<BsonDocument>.Update.Unset("statusChanges.1.reasonCode"));
        result.MatchedCount.ShouldEqual(1L);
    }

    async Task UnsetFailedStepStamp(JobStepId stepId)
    {
        var rows = _client!.GetDatabase(_databaseName).GetCollection<BsonDocument>(WellKnownCollectionNames.FailedJobSteps);
        var result = await rows.UpdateOneAsync(
            new BsonDocument("_id.jobStepId", new BsonBinaryData(stepId.Value, GuidRepresentation.Standard)),
            Builders<BsonDocument>.Update.Unset("executionStamp"));
        result.MatchedCount.ShouldEqual(1L);
    }

    JobsStorage CreateStorage()
    {
        var port = int.TryParse(Environment.GetEnvironmentVariable("CRATIS_CHOREOGRAPHY_SPECS_MONGO_PORT"), out var localPort) ? localPort : 27017;
        _client = new(new MongoClientSettings { Server = new("127.0.0.1", port), ServerSelectionTimeout = TimeSpan.FromSeconds(5) });
        var database = _client.GetDatabase(_databaseName);
        var jobs = new JobStorage(database, a_job_storage.JobTypes);
        return new(jobs, new JobStepStorage(database)) { JobWindow = jobs };
    }
}
