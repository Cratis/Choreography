// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;
using Cratis.Choreography.Jobs.for_Job.given;
using Cratis.Choreography.Serialization;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Orleans.Core;
using Orleans.TestKit;

namespace Cratis.Choreography.Jobs.for_Job;

public class when_recording_resumed_outcomes(ITestOutputHelper output) : Specification
{
    readonly JsonSerializerOptions _options = CratisJsonSerializer.CreateSerializerOptions();
    readonly List<int> _writeSizes = [];
    readonly JobId _jobId = JobId.New();
    readonly SomeJobState _state = new()
    {
        Status = JobStatus.Running,
        StatusChanges = [new() { Status = JobStatus.StartingSteps }, new() { Status = JobStatus.Stopped }, new() { Status = JobStatus.Running }],
        Progress = new() { TotalSteps = 2050, SuccessfulSteps = 1 }
    };
    readonly IJobStorage _jobs = Substitute.For<IJobStorage>();
    readonly SomeJobState _checkpoint = new();
    ResumedJob _job;

    async Task Establish()
    {
        _checkpoint.Status = _state.Status;
        _checkpoint.StatusChanges = _state.StatusChanges;
        _jobs.RecordCountedOutcome(_jobId, Arg.Any<JobStepId>(), Arg.Any<SomeJobState>()).Returns(call =>
        {
            var stepId = call.Arg<JobStepId>();
            var state = call.Arg<SomeJobState>();
            _checkpoint.CompletedStepsCounted.Add(stepId);
            _checkpoint.Progress = state.Progress with { };
            Measure(new { JobId = _jobId, StepId = stepId, state.Progress });
            return Catch<bool>.Success(true);
        });
        _job = await Activate(_state);
    }

    async Task<ResumedJob> Activate(SomeJobState state)
    {
        var silo = new TestKitSilo();
        var storage = Substitute.For<IStorage<SomeJobState>>();
        storage.State = state;
        storage.WriteStateAsync().Returns(_ =>
        {
            Measure(state);
            return Task.CompletedTask;
        });
        silo.Options.StorageFactory = _ => storage;
        var jobsStorage = Substitute.For<IJobsStorage>();
        var stepStorage = Substitute.For<IJobStepStorage>();
        stepStorage.GetForJob(_jobId, Arg.Any<JobStepStatus[]>()).Returns(Task.FromResult(Catch<IImmutableList<JobStepState>>.Success(ImmutableList<JobStepState>.Empty)));
        jobsStorage.GetFor(Arg.Any<string>(), Arg.Any<string>()).Returns(new JobsStorage(_jobs, stepStorage));
        var jobTypes = Substitute.For<IJobTypes>();
        jobTypes.GetFor(Arg.Any<Type>()).Returns(new JobType("resumed-job"));
        silo.AddService(jobsStorage);
        silo.AddService(jobTypes);
        return await silo.CreateGrainAsync<ResumedJob>(_jobId, new JobKey("spec", "spec"));
    }

    async Task Because()
    {
        for (var count = 1; count <= 2048; count++)
        {
            (await _job.OnStepSucceeded(JobStepId.New(), JobStepResult.Succeeded())).IsSuccess.ShouldBeTrue();
            if (count is 64 or 512 or 2048)
            {
                output.WriteLine($"{count} outcomes: {_writeSizes.Count} writes, {_writeSizes.Sum()} bytes total, {_writeSizes.Max()} bytes max");
            }
        }
        var reactivated = await Activate(_checkpoint);
        (await reactivated.OnStepSucceeded(_checkpoint.CompletedStepsCounted[0], JobStepResult.Succeeded())).IsSuccess.ShouldBeTrue();
    }

    void Measure<T>(T state) => _writeSizes.Add(JsonSerializer.SerializeToUtf8Bytes(state, _options).Length);

    [Fact]
    void should_checkpoint_each_new_outcome_in_one_bounded_write_and_acknowledge_a_replay_without_writing()
    {
        _writeSizes.Count.ShouldEqual(2048);
        _writeSizes.Max().ShouldBeLessThan(512);
        _state.CompletedStepsCounted.ShouldEqual(_checkpoint.CompletedStepsCounted);
        _checkpoint.Progress.SuccessfulSteps.ShouldEqual(2049);
    }

    public class ResumedJob : Job<SomeRequest, SomeJobState>, IGrainType
    {
        public Type GrainType => typeof(ISomeJob);

        protected override Task<IImmutableList<JobStepDetails>> PrepareSteps(SomeRequest request) =>
            Task.FromResult<IImmutableList<JobStepDetails>>(ImmutableList<JobStepDetails>.Empty);
    }
}
