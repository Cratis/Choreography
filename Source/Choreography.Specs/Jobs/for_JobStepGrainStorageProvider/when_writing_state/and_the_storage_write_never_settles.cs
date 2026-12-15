// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using OneOf.Types;

namespace Cratis.Choreography.Jobs.for_JobStepGrainStorageProvider.when_writing_state;

public class and_the_storage_write_never_settles : given.a_job_step_storage_provider
{
    Exception _result;

    void Establish()
    {
        _state.StatusChanges.Add(new() { Status = JobStepStatus.Running });
        _jobStepStorage.Save(Arg.Any<JobId>(), Arg.Any<JobStepId>(), Arg.Any<JobStepState>())
            .Returns(new TaskCompletionSource<Cratis.Monads.Catch<None, Storage.Jobs.JobStepError>>().Task);

        var jobsStorage = Substitute.For<IJobsStorage>();
        jobsStorage.GetFor("some-scope", "some-namespace").Returns(new JobsStorage(Substitute.For<IJobStorage>(), _jobStepStorage));
        _provider = new(jobsStorage, TimeSpan.FromMilliseconds(50));
    }

    async Task Because() => _result = await Cratis.Specifications.Catch.Exception(() => _provider.WriteStateAsync(nameof(JobStepState), _grainId, _grainState));

    [Fact] void should_fail_with_a_storage_error() => _result.ShouldBeOfExactType<JobStepGrainStorageProviderError>();
    [Fact] void should_report_the_timeout_as_the_cause() => _result.InnerException.ShouldBeOfExactType<TimeoutException>();
}
