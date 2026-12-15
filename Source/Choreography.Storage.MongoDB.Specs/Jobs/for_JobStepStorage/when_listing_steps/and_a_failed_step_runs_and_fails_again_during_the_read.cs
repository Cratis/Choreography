// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Driver;
using MongoDB.Driver.Core.Events;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStepStorage.when_listing_steps;

public class and_a_failed_step_runs_and_fails_again_during_the_read : Jobs.given.a_database
{
    readonly string _databaseName = $"step-transition-specs-{Guid.NewGuid():N}";
    readonly JobId _jobId = JobId.New();
    readonly JobStepId _stepId = JobStepId.New();
    readonly Guid _executionId = Guid.NewGuid();
    MongoClient _reader;
    MongoClient _writer;
    JobStepStorage _writes;
    int _activeReads;
    int _completedMoves;
    Catch<IImmutableList<JobStepState>> _result;

    async Task Establish()
    {
        var port = int.TryParse(Environment.GetEnvironmentVariable("CRATIS_CHOREOGRAPHY_SPECS_MONGO_PORT"), out var localPort) ? localPort : 27017;
        var settings = new MongoClientSettings { Server = new("127.0.0.1", port), ServerSelectionTimeout = TimeSpan.FromSeconds(5) };
        _writer = new(settings);
        _writes = new(_writer.GetDatabase(_databaseName));
        (await _writes.Save(_jobId, _stepId, Step(JobStepStatus.Failed, 1))).IsSuccess.ShouldBeTrue();

        settings = settings.Clone();
        settings.ClusterConfigurator = cluster => cluster.Subscribe<CommandSucceededEvent>(AfterRead);
        _reader = new(settings);
    }

    async Task Because() => _result = await new JobStepStorage(_reader.GetDatabase(_databaseName)).GetForExecution(_jobId, _executionId);

    [Fact]
    void should_report_an_uncertain_read_instead_of_an_empty_execution()
    {
        _completedMoves.ShouldEqual(2);
        _result.TryGetException(out _).ShouldBeTrue();
    }

    async Task Destroy()
    {
        _reader?.Dispose();
        if (_writer is not null)
        {
            await _writer.DropDatabaseAsync(_databaseName);
            _writer.Dispose();
        }
    }

    void AfterRead(CommandSucceededEvent command)
    {
        if (command.CommandName != "find")
        {
            return;
        }

        var collection = command.Reply["cursor"]["ns"].AsString;

        // Each move completes before the next read starts, leaving the collection it exited empty for that read.
        if (collection == $"{_databaseName}.{WellKnownCollectionNames.JobSteps}" && Interlocked.Increment(ref _activeReads) == 1)
        {
            if (_writes.Save(_jobId, _stepId, Step(JobStepStatus.Running, 2)).GetAwaiter().GetResult().IsSuccess)
            {
                Interlocked.Increment(ref _completedMoves);
            }
        }
        else if (collection == $"{_databaseName}.{WellKnownCollectionNames.FailedJobSteps}" &&
            _writes.MoveToFailed(_jobId, _stepId, Step(JobStepStatus.Failed, 2)).GetAwaiter().GetResult().IsSuccess)
        {
            Interlocked.Increment(ref _completedMoves);
        }
    }

    JobStepState Step(JobStepStatus status, int attempt) => new()
    {
        Id = new(_jobId, _stepId), ExecutionStamp = _executionId, Status = status, Attempt = attempt
    };
}
