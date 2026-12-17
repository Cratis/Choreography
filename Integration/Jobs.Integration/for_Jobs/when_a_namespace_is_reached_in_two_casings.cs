// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace Cratis.Choreography.Jobs.Integration.for_Jobs;

[Collection(JobsClusterCollection.Name)]
public class when_a_namespace_is_reached_in_two_casings : Specification
{
    static readonly TimeSpan _deadline = TimeSpan.FromSeconds(30);
    readonly JobId _id = JobId.New();
    readonly JobKey _key = new(JobsClusterFixture.Scope, $"Casing-{Guid.NewGuid():N}"[..15]);
    JobsClusterFixture _fixture;
    IntegrationJobStopSignals _signals;
    IImmutableList<JobState> _listed;
    StopJobResult _stopResult;
    JobState _storedState;
    int _activations;

    string Database => $"{JobsClusterFixture.DatabaseName}-{_key.Namespace}";

    async Task Establish()
    {
        _fixture = JobsClusterFixture.Shared;
        _signals = IntegrationJobStopSignals.Register(_id);

        // Seed the spelling before storage looks it up, so a cached miss cannot mask the existing database.
        var client = new MongoClient(JobsClusterFixture.ConnectionString);
        await client.GetDatabase(Database).CreateCollectionAsync("casing-spec", cancellationToken: CancellationToken.None);
    }

    async Task Because()
    {
        var jobs = _fixture.Services.GetRequiredService<IJobs>();
        var started = await jobs.Start<IIntegrationJob, IntegrationJobRequest>(_key, _id, new(["held"]) { UseScopedStepKeys = true });
        var storage = _fixture.Services.GetRequiredService<IJobsStorage>().GetFor(_key.Scope, _key.Namespace);
        if (started.TryGetError(out var error))
        {
            var state = await storage.Jobs.GetJob(_id);
            var details = state.TryGetResult(out var job)
                ? string.Join("; ", job.StatusChanges.SelectMany(change => change.ExceptionMessages))
                : state.ToString();
            throw new InvalidOperationException($"Job did not start: {error}. {details}");
        }

        started.AsT0.ShouldEqual(_id);
        await _signals.WorkEntered.Task.WaitAsync(_deadline, TimeProvider.System);

        var other = _key with { Namespace = _key.Namespace.ToLowerInvariant() };
        var manager = _fixture.GrainFactory.GetJobsManager(other.Scope, other.Namespace);
        _listed = await manager.GetJobs(new JobQuery { Take = 10 });
        _stopResult = await jobs.Stop(other, _id);

        var management = _fixture.GrainFactory.GetGrain<IManagementGrain>(0);
        _activations = (await management.GetDetailedGrainStatistics())
            .Count(statistic => statistic.GrainId.TryGetGuidKey(out var id, out _) && id == _id.Value);
        if (_stopResult is StopJobResult.Stopped)
        {
            _signals.ContinueWork.TrySetResult();
            await _signals.WorkCompleted.Task.WaitAsync(_deadline, TimeProvider.System);
            await _signals.StepDeactivating.Task.WaitAsync(_deadline, TimeProvider.System);
        }

        // Rehydration drains in the background. Finish the stop before asking for another pass.
        await manager.Rehydrate();
        _storedState = (await storage.Jobs.GetJob(_id)).AsT0;
    }

    [Fact] void should_list_the_job_under_the_other_spelling() => _listed.Select(job => job.Id).ShouldEqual([_id]);
    [Fact] void should_stop_the_same_job() => _stopResult.ShouldEqual(new StopJobResult.Stopped(_id));
    [Fact] void should_have_only_one_job_activation() => _activations.ShouldEqual(1);
    [Fact] void should_persist_the_stop()
    {
        _storedState.Status.ShouldEqual(JobStatus.Stopped);
        _storedState.Progress.IsStopped.ShouldBeTrue();
        _signals.Stopped.Task.IsCompletedSuccessfully.ShouldBeTrue();
    }

    async Task Destroy()
    {
        try
        {
            _signals.ContinueWork.TrySetResult();
            if (_signals.WorkEntered.Task.IsCompleted)
            {
                await _signals.StepDeactivating.Task.WaitAsync(_deadline, TimeProvider.System);
            }
        }
        finally
        {
            IntegrationJobStopSignals.Remove(_id);
            var client = new MongoClient(JobsClusterFixture.ConnectionString);
            await client.DropDatabaseAsync(Database, CancellationToken.None);
        }
    }
}
