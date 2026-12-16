// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_JobStepGrainStorageProvider.when_writing_state;

public class and_a_stamped_step_completed_successfully : given.a_job_step_storage_provider
{
    readonly Guid _execution = Guid.NewGuid();

    void Establish()
    {
        _state.ExecutionStamp = _execution;
        _state.StatusChanges.Add(new() { Status = JobStepStatus.CompletedSuccessfully });
    }

    Task Because() => _provider.WriteStateAsync(nameof(JobStepState), _grainId, _grainState);

    [Fact] Task should_record_the_success_of_the_step_in_its_execution() => _evidence.Received(1).RecordSuccess(_jobId, _execution, _jobStepId);
    [Fact] Task should_remove_the_state() => _jobStepStorage.Received(1).Remove(_jobId, _jobStepId);
}
