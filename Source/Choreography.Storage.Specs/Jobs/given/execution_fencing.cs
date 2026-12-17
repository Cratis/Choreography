// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using JobError = Cratis.Choreography.Storage.Jobs.JobError;

namespace Cratis.Choreography.Storage.Specs.Jobs.given;

public abstract class execution_fencing : Specification
{
    static readonly DateTimeOffset _created = new(2026, 1, 1, 10, 30, 0, TimeSpan.FromHours(2));
    static readonly JobType _type = new("execution-fencing");
    readonly Guid _oldExecution = Guid.NewGuid();
    readonly Guid _replacement = Guid.NewGuid();
    readonly JobId _owner = JobId.New();
    readonly JobId _otherOwner = JobId.New();
    readonly JobId _missing = JobId.New();
    JobState[] _jobs;
    bool[] _reopened;
    bool[] _removed;
    JobState _reopenedJob;
    JobError _missingError;
    Guid?[] _remainingStamps;
    (int Stamped, int Unstamped) _restartStepCounts;
    JobId[] _owners;

    protected abstract JobsStorage Storage { get; }

    protected async Task ExerciseFences()
    {
        var reloaded = (await Storage.Jobs.GetJob(_jobs[0].Id)).AsT0;
        _reopened = [
            await Reopen(_jobs[0].Id, reloaded.ExecutionId),
            await Reopen(_jobs[1].Id, _oldExecution),
            await Reopen(_jobs[2].Id, _oldExecution),
            await Reopen(_jobs[2].Id, null),
            await Reopen(_jobs[3].Id, null),
            await Reopen(_missing, _oldExecution)];
        _reopenedJob = (await Storage.Jobs.GetJob(_jobs[0].Id)).AsT0;
        _missingError = (await Storage.Jobs.GetJob(_missing)).AsT1;
        _removed = [
            (await Storage.Jobs.RemoveTerminal(_jobs[4].Id, _oldExecution, _created.AddDays(1))).AsT0,
            (await Storage.Jobs.RemoveTerminal(_jobs[5].Id, _oldExecution, _created.AddDays(1))).AsT0,
            (await Storage.Jobs.RemoveTerminal(_jobs[6].Id, _oldExecution, _created)).AsT0,
            (await Storage.Jobs.RemoveTerminal(_jobs[0].Id, _replacement, null)).AsT0];
        _owners = (await Storage.JobSteps.GetJobIdsWithSteps()).AsT0.ToArray();
        _restartStepCounts = ((await Storage.JobSteps.CountForRestart(_owner, _replacement)).AsT0,
            (await Storage.JobSteps.CountForRestart(_owner, null)).AsT0);
        (await Storage.JobSteps.RemoveAllForJob(_owner, _oldExecution)).IsSuccess.ShouldBeTrue();
        _remainingStamps = (await Storage.JobSteps.GetForJob(_owner)).AsT0.Select(step => step.ExecutionStamp).ToArray();
    }

    protected void ReloadAndReplaceOnlyTheMatchingFailedExecution() => _reopened.ShouldEqual([true, false, false, false, true, false]);
    protected void PersistTheReplacementExecution() => (_reopenedJob.Status, _reopenedJob.ExecutionId).ShouldEqual((JobStatus.PreparingJob, (Guid?)_replacement));
    protected void NotCreateAMissingJob() => _missingError.ShouldEqual(JobError.NotFound);
    protected void RemoveOnlyTheMatchingTerminalExecutionOlderThanTheCutoff() => _removed.ShouldEqual([true, false, false, false]);
    protected void CountStepsThatMayBelongToTheExecutionBeingRestarted() => _restartStepCounts.ShouldEqual((2, 4));
    protected void LeaveTheReplacementAndUnstampedSteps() => _remainingStamps.ToHashSet().SetEquals([_replacement, null]).ShouldBeTrue();
    protected void FindStepOwnersForOrphanCleanup() => _owners.ToHashSet().SetEquals([_owner, _otherOwner]).ShouldBeTrue();

    protected async Task RemoveOnlyTheObservedTerminalCheckpoint()
    {
        var job = Job(JobId.New(), JobStatus.Failed, _oldExecution);
        job.StatusChanges = [new() { Status = JobStatus.Failed, Occurred = _created.AddHours(1) }];
        (await Storage.Jobs.Save(job.Id, job)).IsSuccess.ShouldBeTrue();
        var count = (await Storage.Jobs.GetJob(job.Id)).AsT0.StatusChanges.Count;

        job.Status = JobStatus.Running;
        job.StatusChanges.Add(new() { Status = JobStatus.Running, Occurred = _created.AddHours(2) });
        (await Storage.Jobs.TryReopen(job.Id, _oldExecution, JobStatus.Failed, job)).AsT0.ShouldBeTrue();
        var cutoff = _created.AddDays(1);
        (await Storage.Jobs.RemoveTerminal(job.Id, _oldExecution, cutoff, 2)).AsT0.ShouldBeFalse();

        job.Status = JobStatus.Failed;
        job.StatusChanges.Add(new() { Status = JobStatus.Failed, Occurred = _created.AddHours(3) });
        (await Storage.Jobs.Save(job.Id, job)).IsSuccess.ShouldBeTrue();
        (await Storage.Jobs.RemoveTerminal(job.Id, _oldExecution, cutoff, count)).AsT0.ShouldBeFalse();
        (await Storage.Jobs.RemoveTerminal(job.Id, _oldExecution, cutoff, -1)).AsT0.ShouldBeFalse();
        (await Storage.Jobs.RemoveTerminal(job.Id, _replacement, cutoff, 3)).AsT0.ShouldBeFalse();
        (await Storage.Jobs.RemoveTerminal(job.Id, _oldExecution, _created, 3)).AsT0.ShouldBeFalse();
        (await Storage.Jobs.RemoveTerminal(job.Id, _oldExecution, cutoff, 3)).AsT0.ShouldBeTrue();
        (await Storage.Jobs.GetJob(job.Id)).AsT1.ShouldEqual(JobError.NotFound);
    }

    protected async Task ReadTerminalMetadataWithinTheSweep(bool supportsOrderedSummaries = true)
    {
        var window = Storage.JobWindow;
        window.ShouldNotBeNull();
        const JobWindowCapabilities Required = JobWindowCapabilities.ConditionalFail | JobWindowCapabilities.FencedRemoval | JobWindowCapabilities.ReasonCode;
        (window.Capabilities & Required).ShouldEqual(Required);
        window.Capabilities.HasFlag(JobWindowCapabilities.OrderedSummaries).ShouldEqual(supportsOrderedSummaries);
        var unknown = Job(Guid.Parse("00000000-0000-0000-0000-000000000001"), JobStatus.Failed, _oldExecution);
        unknown.Type = new("NoLongerRegistered");
        unknown.Request = new UnknownRequest("A request the provider must not deserialize");
        unknown.StatusChanges =
        [
            new() { Status = JobStatus.Running, Occurred = _created.AddHours(1) },
            new()
            {
                Status = JobStatus.Failed,
                Occurred = _created.AddHours(2),
                ExceptionMessages = [JobSummary.UnresolvableJobFailureMessage(unknown.Type)]
            }
        ];
        var end = Job(Guid.Parse("00000000-0000-0000-0000-000000000002"), JobStatus.Failed, _oldExecution);
        (await Storage.Jobs.Save(unknown.Id, unknown)).IsSuccess.ShouldBeTrue();
        (await Storage.Jobs.Save(end.Id, end)).IsSuccess.ShouldBeTrue();
        var beyondEnd = Job(Guid.Parse("00000000-0000-0000-0000-000000000003"), JobStatus.Failed, _oldExecution);
        (await Storage.Jobs.Save(beyondEnd.Id, beyondEnd)).IsSuccess.ShouldBeTrue();

        var query = new JobQuery { Statuses = [JobStatus.Failed], CreatedBefore = _created.AddDays(1), Take = 1 };

        // Other contract cases use the same fixture. Filter this sweep to its intended key range.
        var start = (_created, (JobId)Guid.Empty);
        var newest = (await window.GetSummaries(query with { After = start, Through = (_created, end.Id), NewestFirst = true })).AsT0.Single();
        newest.Id.ShouldEqual(end.Id);
        (await window.GetSummaries(query with { Take = 0 })).AsT0.ShouldBeEmpty();
        var first = (await window.GetSummaries(query with { After = start, Through = (newest.Created, newest.Id) })).AsT0.Single();
        (first.Id, first.LastStatusChangeOccurred, first.WasFailedByUnresolvableJobWindow).ShouldEqual((unknown.Id, (DateTimeOffset?)_created.AddHours(2), true));
        var second = (await window.GetSummaries(query with { After = (first.Created, first.Id), Through = (newest.Created, newest.Id) })).AsT0.Single();
        second.Id.ShouldEqual(end.Id);
        (await window.GetSummaries(query with { After = (second.Created, second.Id), Through = (newest.Created, newest.Id), NewestFirst = true })).AsT0.ShouldBeEmpty();
        (await window.GetSummaries(query with { After = (second.Created, second.Id), Through = (newest.Created, newest.Id) })).AsT0.ShouldBeEmpty();
    }

    protected async Task FenceWindowFailureAndRemovalAcrossResume()
    {
        var window = Storage.JobWindow;
        window.ShouldNotBeNull();
        var job = Job(JobId.New(), JobStatus.Running, _oldExecution);
        job.StatusChanges = [new() { Status = JobStatus.Running, Occurred = _created.AddHours(1) }];
        (await Storage.Jobs.Save(job.Id, job)).IsSuccess.ShouldBeTrue();
        var firstFailure = new JobStatusChanged
        {
            Status = JobStatus.Failed,
            Occurred = _created.AddHours(2),
            ReasonCode = JobFailureReason.UnresolvableJobWindow
        };
        (await window.TryFail(job.Id, _oldExecution, [JobStatus.Running], 0, firstFailure)).AsT0.ShouldBeFalse();
        (await window.TryFail(job.Id, _oldExecution, [JobStatus.Running], 1, firstFailure)).AsT0.ShouldBeTrue();
        var failed = (await Storage.Jobs.GetJob(job.Id)).AsT0;
        failed.StatusChanges[^1].ReasonCode.ShouldEqual(JobFailureReason.UnresolvableJobWindow);
        var query = new JobQuery { Statuses = [JobStatus.Failed], Through = (_created, job.Id), NewestFirst = true, Take = 1 };
        var summary = (await window.GetSummaries(query)).AsT0.Single();
        (summary.Id, summary.WasFailedByUnresolvableJobWindow).ShouldEqual((job.Id, true));
        failed.Status = JobStatus.Running;
        failed.StatusChanges.Add(new() { Status = JobStatus.Running, Occurred = _created.AddHours(3) });
        (await Storage.Jobs.TryReopen(job.Id, _oldExecution, JobStatus.Failed, failed)).AsT0.ShouldBeTrue();
        (await window.TryFail(job.Id, _oldExecution, [JobStatus.Running], 3, firstFailure with { Occurred = _created.AddHours(4) })).AsT0.ShouldBeTrue();
        (await window.TryRemoveTerminal(job.Id, _oldExecution, _created.AddDays(1), 2)).AsT0.ShouldBeFalse();
        (await Storage.Jobs.GetJob(job.Id)).AsT0.Status.ShouldEqual(JobStatus.Failed);
    }

    protected async Task ReadLegacyFailureWithoutReasonCode(Func<JobId, Task> removeReasonCodeField)
    {
        var job = Job(JobId.New(), JobStatus.Failed, _oldExecution);
        job.StatusChanges =
        [
            new() { Status = JobStatus.Running, Occurred = _created.AddHours(1) },
            new()
            {
                Status = JobStatus.Failed,
                Occurred = _created.AddHours(2),
                ExceptionMessages = [JobSummary.UnresolvableJobFailureMessage(job.Type)]
            }
        ];
        (await Storage.Jobs.Save(job.Id, job)).IsSuccess.ShouldBeTrue();
        await removeReasonCodeField(job.Id);
        var reloaded = (await Storage.Jobs.GetJob(job.Id)).AsT0;
        reloaded.StatusChanges[^1].ReasonCode.ShouldBeNull();
        JobSummary.FromState(reloaded).WasFailedByUnresolvableJobWindow.ShouldBeTrue();
    }

    protected async Task RemoveOnlyUnstampedStepsForTheJob()
    {
        // Exercise both the active and failed stores, with steps both with and without a stamp in each.
        await SaveStep(_owner, null, JobStepStatus.Running);
        await SaveStep(_owner, _replacement, JobStepStatus.Failed);
        await SaveStep(_otherOwner, null, JobStepStatus.Failed);

        (await Storage.JobSteps.RemoveUnstampedForJob(_owner)).IsSuccess.ShouldBeTrue();

        var remaining = (await Storage.JobSteps.GetForJob(_owner)).AsT0;
        remaining.Select(step => (step.Status, step.ExecutionStamp)).ShouldContainOnly(
            [(JobStepStatus.Running, _replacement), (JobStepStatus.Failed, _replacement)]);
        var otherRemaining = (await Storage.JobSteps.GetForJob(_otherOwner)).AsT0;
        otherRemaining.Select(step => step.ExecutionStamp).ShouldContainOnly([_oldExecution, null]);
    }

    protected async Task RemoveOnlyCapturedUnstampedSteps(Func<JobStepId, Task>? unsetFailedStepStamp = null)
    {
        var jobId = JobId.New();
        var active = await SaveStep(jobId, null, JobStepStatus.Running);
        var failed = await SaveStep(jobId, null, JobStepStatus.Failed);
        var becomingStamped = await SaveStep(jobId, null, JobStepStatus.Running);
        if (unsetFailedStepStamp is not null)
        {
            await unsetFailedStepStamp(failed);
        }

        var captured = new[] { active, failed, becomingStamped };
        var uncaptured = await SaveStep(jobId, null, JobStepStatus.Failed);
        var stamped = new JobStepState { Id = new(jobId, becomingStamped), ExecutionStamp = _replacement, Status = JobStepStatus.Running };
        (await Storage.JobSteps.Save(jobId, becomingStamped, stamped)).RethrowError();

        (await Storage.JobSteps.RemoveUnstampedForJob(jobId, captured)).RethrowError();

        var remaining = (await Storage.JobSteps.GetForJob(jobId)).AsT0;
        remaining.Select(step => (step.Id.JobStepId, step.ExecutionStamp)).ShouldContainOnly([(becomingStamped, _replacement), (uncaptured, null)]);
    }

    static JobState Job(JobId id, JobStatus status, Guid? executionId) => new()
    {
        Id = id,
        Type = _type,
        Status = status,
        Created = _created,
        ExecutionId = executionId
    };

    async Task Establish()
    {
        _jobs = [
            Job(JobId.New(), JobStatus.Failed, _oldExecution),
            Job(JobId.New(), JobStatus.Running, _oldExecution),
            Job(JobId.New(), JobStatus.Failed, _replacement),
            Job(JobId.New(), JobStatus.Failed, null),
            Job(JobId.New(), JobStatus.Failed, _oldExecution),
            Job(JobId.New(), JobStatus.Failed, _replacement),
            Job(JobId.New(), JobStatus.Failed, _oldExecution)];
        foreach (var job in _jobs)
        {
            var saved = await Storage.Jobs.Save(job.Id, job);
            (saved.IsSuccess ? "saved" : saved.AsT2.ToString()).ShouldEqual("saved");
        }

        // Both active and failed step stores may hold records of the removed execution.
        await SaveStep(_owner, _oldExecution, JobStepStatus.Running);
        await SaveStep(_owner, _oldExecution, JobStepStatus.Failed);
        await SaveStep(_owner, _replacement, JobStepStatus.Running);
        await SaveStep(_owner, null, JobStepStatus.Failed);
        await SaveStep(_otherOwner, _oldExecution, JobStepStatus.Failed);
    }

    async Task<bool> Reopen(JobId id, Guid? expected) =>
        (await Storage.Jobs.TryReopenFailed(id, expected, Job(id, JobStatus.PreparingJob, _replacement))).AsT0;

    async Task<JobStepId> SaveStep(JobId jobId, Guid? stamp, JobStepStatus status)
    {
        var stepId = JobStepId.New();
        var step = new JobStepState { Id = new(jobId, stepId), ExecutionStamp = stamp, Status = status };
        (await Storage.JobSteps.Save(jobId, stepId, step)).IsSuccess.ShouldBeTrue();
        return stepId;
    }

    sealed record UnknownRequest(string Message) : IJobRequest;
}
