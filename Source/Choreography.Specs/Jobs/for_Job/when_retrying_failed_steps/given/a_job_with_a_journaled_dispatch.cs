// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.InMemory;
using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps.given;

public class a_job_with_a_journaled_dispatch : a_job_that_completed_with_failures
{
    protected readonly Guid _execution = Guid.NewGuid();
    protected readonly IJobStepDispatchStorage _journal = new JobStepDispatchStorage();

    protected override IJobStepDispatchStorage CreateDispatchStore() => _journal;

    protected async Task RecordNotLaunched(int attempt)
    {
        (await _journal.RecordOutcome(_jobId, _execution, _failedId, attempt, JobStepDispatchOutcome.NotLaunched, null)).AsT0.ShouldBeTrue();
    }

    async Task Establish()
    {
        _job.RetryFailedStepsAllowed = true;
        _job.CurrentState.ExecutionId = _execution;
        _job.CurrentState.UsesStepDispatchJournal = true;
        StoredJobStep(_failedId).Status = JobStepStatus.Failed;
        StoredJobStep(_failedId).ExecutionStamp = _execution;
        (await _journal.SetActiveExecution(_jobId, _execution)).AsT0.ShouldBeTrue();
        (await _journal.RecordDispatch(_jobId, _execution, _failedId, 1)).AsT0.ShouldBeTrue();
    }
}
