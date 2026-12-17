// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs;

public class when_journaling_a_large_job : Specification
{
    const int StepCount = 64;
    readonly string _databaseName = $"large-dispatch-{Guid.NewGuid():N}";
    readonly JobId _job = JobId.New();
    readonly Guid _execution = Guid.NewGuid();
    readonly string _payload = new('x', 320 * 1024);
    MongoClient _client;
    IJobStepDispatchStorage _journal;

    async Task Establish()
    {
        var port = int.TryParse(Environment.GetEnvironmentVariable("CRATIS_CHOREOGRAPHY_SPECS_MONGO_PORT"), out var localPort) ? localPort : 27017;
        _client = new(new MongoClientSettings { Server = new("127.0.0.1", port), ServerSelectionTimeout = TimeSpan.FromSeconds(5) });
        _journal = new JobStepDispatchStorage(_client.GetDatabase(_databaseName), TransientRetry.Default);
        var opened = await _journal.SetActiveExecution(_job, _execution);
        opened.RethrowError();
        opened.AsT0.ShouldBeTrue();
    }

    [Fact]
    async Task should_replay_results_whose_total_size_exceeds_the_document_limit()
    {
        await Parallel.ForEachAsync(Enumerable.Range(0, StepCount), new ParallelOptions { MaxDegreeOfParallelism = 8 }, async (_, _) =>
        {
            var step = JobStepId.New();
            var intent = await _journal.RecordDispatch(_job, _execution, step, 1);
            intent.RethrowError();
            intent.AsT0.ShouldBeTrue();
            var written = await _journal.RecordOutcome(_job, _execution, step, 1, JobStepDispatchOutcome.Succeeded, _payload);
            written.RethrowError();
            written.AsT0.ShouldBeTrue();
        });

        var read = await _journal.Read(_job, _execution);
        read.RethrowError();
        var records = read.AsT0;
        records.Count.ShouldEqual(StepCount);
        records.All(record => record.Outcome == JobStepDispatchOutcome.Succeeded && record.Result == _payload).ShouldBeTrue();
    }

    [Fact]
    async Task should_checkpoint_a_terminal_failure_for_a_single_result_over_the_document_limit()
    {
        var job = JobId.New();
        var execution = Guid.NewGuid();
        var opened = await _journal.SetActiveExecution(job, execution);
        opened.RethrowError();
        opened.AsT0.ShouldBeTrue();

        var step = JobStepId.New();
        var intent = await _journal.RecordDispatch(job, execution, step, 1);
        intent.RethrowError();
        intent.AsT0.ShouldBeTrue();

        // The UTF-8 size, not the number of characters, exceeds Mongo's document limit.
        var oversized = new string('é', (8 * 1024 * 1024) + 1);
        var written = await _journal.RecordOutcome(job, execution, step, 1, JobStepDispatchOutcome.Succeeded, oversized);
        written.RethrowError();
        written.AsT0.ShouldBeFalse();

        var checkpoint = await _journal.RecordCounted(job, execution, step, 1);
        checkpoint.RethrowError();
        checkpoint.AsT0.ShouldBeTrue();
        var read = await _journal.ReadStep(job, execution, step);
        read.RethrowError();
        read.AsT0.ShouldNotBeNull();
        read.AsT0.Counted.ShouldBeTrue();
        read.AsT0.Outcome.ShouldEqual(JobStepDispatchOutcome.ResultTooLarge);
        read.AsT0.Result.ShouldBeNull();
    }

    async Task Destroy()
    {
        await _client.DropDatabaseAsync(_databaseName);
        _client.Dispose();
    }
}
