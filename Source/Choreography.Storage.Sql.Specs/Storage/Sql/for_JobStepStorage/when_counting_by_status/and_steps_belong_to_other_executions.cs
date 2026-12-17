// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;

namespace Cratis.Choreography.Storage.Sql.for_JobStepStorage.when_counting_by_status;

public class and_steps_belong_to_other_executions : given.job_steps_in_storage
{
    readonly Guid _execution = Guid.NewGuid();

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
        var step = AJobStepState(_jobId, id, status);
        step.ExecutionStamp = execution;
        (await _storage.Save(_jobId, id, step)).RethrowError();
    }
}
