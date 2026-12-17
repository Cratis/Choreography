// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.for_JobStep.given;
using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_cleaning_up_terminal_jobs;

public class with_a_provider_without_stamped_removal : given.the_manager
{
    readonly JobId _id = JobId.New();
    readonly Guid _incarnation = Guid.NewGuid();
    readonly JobStepPlanStorage _plans = new();
    readonly ILogger<JobsManager> _logger = Substitute.For<ILogger<JobsManager>>();
    readonly PlannedJobStep _step = new(JobStepId.New(), new JobStepType("step"), new(0), "type", "{}");

    protected override JobsOptions CreateOptions() => new() { TerminalJobRetention = TimeSpan.FromHours(1) };
    protected override IJobStorage ProvideJobStorage(IJobStorage storage) => new job_storage_without_metadata(storage);
    protected override IJobStepPlanStorage CreatePlanStore() => _plans;
    protected override ILogger<JobsManager> CreateLogger() => _logger;

    async Task Establish()
    {
        _logger.IsEnabled(LogLevel.Warning).Returns(true);
        _logger.IsEnabled(LogLevel.Error).Returns(true);
        _storedJobs.Add(new JobState
        {
            Id = _id,
            ExecutionId = Guid.NewGuid(),
            Status = JobStatus.CompletedSuccessfully,
            Created = DateTimeOffset.UtcNow.AddHours(-4),
            StoredStepPlanIncarnation = _incarnation,
            HasStoredStepPlan = true
        });
        (await _plans.Save(_id, _incarnation, [_step])).RethrowError();
    }

    async Task Because()
    {
        await _manager.CleanupDeadJobs();
        await _manager.CleanupDeadJobs();
    }

    [Fact]
    void should_log_an_error_once_that_removal_is_not_supported() => _logger.ReceivedCalls()
        .Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log) && call.GetArguments()[3] is NotSupportedException)
        .Select(call => (LogLevel)call.GetArguments()[0]!)
        .ShouldEqual<LogLevel>([LogLevel.Error]);

    [Fact]
    void should_not_fall_back_to_unfenced_removal()
    {
        _jobStorage.DidNotReceive().Remove(_id);
        _jobStorage.DidNotReceive().RemoveTerminal(_id);
    }

    [Fact] void should_not_clean_up_steps_as_if_the_row_was_removed() => _jobStepStorage.DidNotReceive().RemoveUnstampedForJob(_id, Arg.Any<IReadOnlyCollection<JobStepId>>());
    [Fact] async Task should_leave_the_plan_referenced_by_the_job() => (await _plans.GetForJob(_id, _incarnation)).AsT0.ShouldEqual<PlannedJobStep>([_step]);
}
