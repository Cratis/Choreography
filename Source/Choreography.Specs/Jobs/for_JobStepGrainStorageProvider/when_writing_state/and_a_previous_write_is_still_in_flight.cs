// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using OneOf.Types;

namespace Cratis.Choreography.Jobs.for_JobStepGrainStorageProvider.when_writing_state;

public class and_a_previous_write_is_still_in_flight : given.a_job_step_storage_provider
{
    TaskCompletionSource<Cratis.Monads.Catch<None, Storage.Jobs.JobStepError>> _firstSave;
    Exception _firstResult;
    Task _secondWrite;
    int _savesWhilePending;

    async Task Establish()
    {
        _state.StatusChanges.Add(new() { Status = JobStepStatus.Running });
        _firstSave = new();
        _jobStepStorage.Save(Arg.Any<JobId>(), Arg.Any<JobStepId>(), Arg.Any<JobStepState>())
            .Returns(_firstSave.Task, Task.FromResult<Cratis.Monads.Catch<None, Storage.Jobs.JobStepError>>(default(None)));

        var jobsStorage = Substitute.For<IJobsStorage>();
        jobsStorage.GetFor("some-scope", "some-namespace").Returns(new JobsStorage(Substitute.For<IJobStorage>(), _jobStepStorage));
        _provider = new(jobsStorage, TimeSpan.FromMilliseconds(100));

        _firstResult = await Cratis.Specifications.Catch.Exception(() => _provider.WriteStateAsync(nameof(JobStepState), _grainId, _grainState));
    }

    async Task Because()
    {
        _secondWrite = _provider.WriteStateAsync(nameof(JobStepState), _grainId, _grainState);
        await Task.Delay(20);
        _savesWhilePending = _jobStepStorage.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IJobStepStorage.Save));
        _firstSave.SetResult(default(None));
        await _secondWrite;
    }

    [Fact] void should_have_timed_out_the_first_write() => _firstResult.ShouldBeOfExactType<JobStepGrainStorageProviderError>();
    [Fact] void should_not_issue_the_second_write_while_the_first_is_pending() => _savesWhilePending.ShouldEqual(1);
    [Fact] Task should_issue_the_second_write_after_the_first_settled() => _jobStepStorage.Received(2).Save(_jobId, _jobStepId, _state);
}
