// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager;

[PerFactSpecificationLifecycle]
public class when_the_running_job_scan_reaches_its_limit : given.the_manager
{
    readonly JobType _registeredType = new("RegisteredJob");
    readonly JobType _unresolvableType = new("UnresolvableJob");
    readonly DateTimeOffset _created = DateTimeOffset.UtcNow.AddHours(-2);
    JobState _first;
    JobState _fifth;

    protected override bool HasWindowStorage => true;

    protected override JobsOptions CreateOptions() => new()
    {
        UnresolvableJobWindow = TimeSpan.FromMinutes(30),
        UnresolvableJobTimeout = TimeSpan.Zero,
        MaxTerminalJobsPerCleanup = 1
    };

    void Establish()
    {
        _jobTypes.GetClrTypeFor(_registeredType).Returns(Result.Success<Type, IJobTypes.GetClrTypeForError>(typeof(NullJobWithSomeRequest)));
        _jobTypeCoverage.IsAdvertised(_unresolvableType).Returns(false);
        _windowStorage.TryRemoveTerminal(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<int>()).Returns(Catch.Success(false));
        _windowStorage.TryFail(Arg.Any<JobId>(), Arg.Any<Guid?>(), Arg.Any<JobStatus[]>(), Arg.Any<int>(), Arg.Any<JobStatusChanged>()).Returns(Catch.Success(true));
        _first = Add(_registeredType, 0);
        for (var i = 1; i < 4; i++)
        {
            Add(_registeredType, i);
        }
        _fifth = Add(_unresolvableType, 4);
    }

    [Fact]
    async Task should_reach_the_fifth_job_on_the_second_tick_even_with_the_preparing_job_timeout_off()
    {
        await _silo.TimerRegistry.FireAllAsync();
        await _windowStorage.DidNotReceive().TryFail(_fifth.Id, _fifth.ExecutionId, Arg.Any<JobStatus[]>(), 2, Arg.Any<JobStatusChanged>());

        await _silo.TimerRegistry.FireAllAsync();
        await _windowStorage.Received(1).TryFail(_fifth.Id, _fifth.ExecutionId, Arg.Any<JobStatus[]>(), 2, Arg.Any<JobStatusChanged>());
    }

    [Fact]
    async Task should_revisit_earlier_jobs_after_reaching_the_end()
    {
        await _silo.TimerRegistry.FireAllAsync();
        _first.Type = _unresolvableType;
        await _silo.TimerRegistry.FireAllAsync();
        await _windowStorage.DidNotReceive().TryFail(_first.Id, _first.ExecutionId, Arg.Any<JobStatus[]>(), 2, Arg.Any<JobStatusChanged>());

        await _silo.TimerRegistry.FireAllAsync();
        await _windowStorage.Received(1).TryFail(_first.Id, _first.ExecutionId, Arg.Any<JobStatus[]>(), 2, Arg.Any<JobStatusChanged>());
    }

    [Fact]
    async Task should_revisit_earlier_jobs_when_inserts_continue_beyond_the_initial_end()
    {
        await _silo.TimerRegistry.FireAllAsync();
        _first.Type = _unresolvableType;
        _storedJobs.Remove(_fifth);
        for (var tick = 0; tick < 2; tick++)
        {
            for (var insert = 0; insert < 4; insert++)
            {
                Add(_registeredType, 5 + (tick * 4) + insert);
            }
            await _silo.TimerRegistry.FireAllAsync();
        }

        await _windowStorage.Received(1).TryFail(_first.Id, _first.ExecutionId, Arg.Any<JobStatus[]>(), 2, Arg.Any<JobStatusChanged>());
    }

    JobState Add(JobType type, int creationOffset)
    {
        var job = new JobState
        {
            Id = JobId.New(),
            Type = type,
            Created = _created.AddMinutes(creationOffset),
            ExecutionId = Guid.NewGuid(),
            Status = JobStatus.Running,
            StatusChanges =
            [
                new() { Status = JobStatus.StartingSteps, Occurred = _created.AddMinutes(10) },
                new() { Status = JobStatus.Running, Occurred = _created.AddMinutes(11) }
            ]
        };
        _storedJobs.Add(job);
        return job;
    }
}
