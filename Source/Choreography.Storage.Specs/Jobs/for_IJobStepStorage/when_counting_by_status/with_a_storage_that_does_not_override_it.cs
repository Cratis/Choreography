// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Storage.Jobs.for_IJobStepStorage.when_counting_by_status;

public class with_a_storage_that_does_not_override_it : Specification
{
    IJobStepStorage _storage;
    Catch<IReadOnlyDictionary<JobStepStatus, int>> _result;

    void Establish()
    {
        var storage = Substitute.For<IJobStepStorage>();
        storage.GetForJob(Arg.Any<JobId>()).Returns(Task.FromResult(Catch<IImmutableList<JobStepState>>.Success(new JobStepState[]
        {
            new() { Status = JobStepStatus.Running },
            new() { Status = JobStepStatus.Running },
            new() { Status = JobStepStatus.CompletedWithFailure }
        }.ToImmutableList())));
        _storage = new given.legacy_step_storage(storage);
    }

    async Task Because() => _result = await _storage.CountByStatus(JobId.New());

    [Fact] void should_group_the_steps_it_reads() => _result.AsT0.ShouldEqual(new Dictionary<JobStepStatus, int> { [JobStepStatus.Running] = 2, [JobStepStatus.CompletedWithFailure] = 1 });
}
