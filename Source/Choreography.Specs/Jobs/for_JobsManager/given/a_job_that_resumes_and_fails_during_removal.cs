// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_JobsManager.given;

public abstract class a_job_that_resumes_and_fails_during_removal : the_manager
{
    readonly JobId _id = JobId.New();
    readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    protected override JobsOptions CreateOptions() => new() { TerminalJobRetention = TimeSpan.FromHours(1) };

    void Establish()
    {
        _storedJobs.Add(new()
        {
            Id = _id,
            ExecutionId = Guid.NewGuid(),
            Status = JobStatus.Failed,
            Created = _now.AddDays(-2),
            StatusChanges =
            [
                new() { Status = JobStatus.StartingSteps, Occurred = _now.AddDays(-2) },
                new() { Status = JobStatus.Running, Occurred = _now.AddDays(-2) },
                new() { Status = JobStatus.Failed, Occurred = _now.AddDays(-1) }
            ]
        });
        if (HasWindowStorage)
        {
            _windowStorage.TryRemoveTerminal(_id, Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<int>())
                .Returns(call => DeleteAfterResumeAndFailure(call.Arg<int>()));
        }
        else
        {
            _jobStorage.RemoveTerminal(_id, Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>(), Arg.Any<int>())
                .Returns(call => DeleteAfterResumeAndFailure(call.Arg<int>()));
        }
        _jobStorage.RemoveTerminal(_id, Arg.Any<Guid?>(), Arg.Any<DateTimeOffset?>())
            .Returns(_ => DeleteAfterResumeAndFailure(null));
    }

    protected void VerifyNewFailureIsKept() => _storedJobs.Single().StatusChanges[^1].Occurred.ShouldEqual(_now);

    Cratis.Monads.Catch<bool> DeleteAfterResumeAndFailure(int? expectedStatusChanges)
    {
        // ResumeFailed appends Running without changing the execution ID. The subsequent failure appends again.
        var job = _storedJobs.Single();
        job.StatusChanges.Add(new() { Status = JobStatus.Running, Occurred = _now.AddMinutes(-1) });
        job.StatusChanges.Add(new() { Status = JobStatus.Failed, Occurred = _now });
        return Catch.Success((expectedStatusChanges is null || expectedStatusChanges == job.StatusChanges.Count) && _storedJobs.Remove(job));
    }
}
