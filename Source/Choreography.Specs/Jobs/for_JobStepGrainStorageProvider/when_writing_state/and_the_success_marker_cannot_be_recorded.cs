// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_JobStepGrainStorageProvider.when_writing_state;

public class and_the_success_marker_cannot_be_recorded : given.a_job_step_storage_provider
{
    Exception _exception;

    void Establish()
    {
        _state.ExecutionStamp = Guid.NewGuid();
        _state.StatusChanges.Add(new() { Status = JobStepStatus.CompletedSuccessfully });
        _evidence.RecordSuccess(Arg.Any<JobId>(), Arg.Any<Guid>(), Arg.Any<JobStepId>())
            .Returns(Task.FromResult<Monads.Catch>(new InvalidOperationException("storage is down")));
    }

    async Task Because() => _exception = await Catch.Exception(() => _provider.WriteStateAsync(nameof(JobStepState), _grainId, _grainState));

    [Fact] void should_report_the_failed_write() => _exception.ShouldNotBeNull();
    [Fact] Task should_keep_the_step_row_so_the_success_is_not_lost() => _jobStepStorage.DidNotReceive().Remove(_jobId, _jobStepId);
}
