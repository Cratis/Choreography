// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs.for_IJobStepStorage.given;

namespace Cratis.Choreography.Storage.Jobs.for_IJobStepStorage.when_counting_by_status_for_an_execution;

public class with_a_legacy_provider : Specification
{
    readonly JobId _jobId = JobId.New();
    readonly Guid _execution = Guid.NewGuid();
    readonly IJobStepStorage _storage = new legacy_step_storage(new InMemory.JobStepStorage());

    async Task Establish()
    {
        await Save(JobStepStatus.Running, _execution);
        await Save(JobStepStatus.CompletedWithFailure, Guid.NewGuid());
        await Save(JobStepStatus.Failed, null);
    }

    [Fact]
    async Task should_count_only_current_and_unstamped_steps() =>
        (await _storage.CountByStatus(_jobId, _execution)).AsT0.ShouldContainOnly(new Dictionary<JobStepStatus, int>
        {
            [JobStepStatus.Running] = 1,
            [JobStepStatus.Failed] = 1
        });

    [Fact]
    async Task should_count_all_steps_when_no_execution_is_given() =>
        (await _storage.CountByStatus(_jobId, null)).AsT0.ShouldContainOnly(new Dictionary<JobStepStatus, int>
        {
            [JobStepStatus.Running] = 1,
            [JobStepStatus.CompletedWithFailure] = 1,
            [JobStepStatus.Failed] = 1
        });

    async Task Save(JobStepStatus status, Guid? execution)
    {
        var id = JobStepId.New();
        (await _storage.Save(_jobId, id, new JobStepState { Id = new(_jobId, id), Status = status, ExecutionStamp = execution })).RethrowError();
    }
}
