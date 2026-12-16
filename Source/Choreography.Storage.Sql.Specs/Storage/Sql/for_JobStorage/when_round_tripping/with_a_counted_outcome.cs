// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Storage.Sql.for_JobStorage.when_round_tripping;

public class with_a_counted_outcome : given.jobs_in_storage
{
    readonly JobStepId _legacy = JobStepId.New();
    readonly JobStepId _counted = JobStepId.New();
    JobState _result;

    async Task Establish()
    {
        _firstJob.CompletedStepsCounted = [_legacy];
        _firstJob.Progress.SuccessfulSteps = 1;
        (await _storage.Save(_firstJob.Id, _firstJob)).IsSuccess.ShouldBeTrue();
    }

    async Task Because()
    {
        var resumed = (await _storage.Read<JobState>(_firstJob.Id)).AsT0;
        resumed.CompletedStepsCounted.Add(_counted);
        resumed.Progress.SuccessfulSteps++;
        IJobStorage storage = _storage;
        (await storage.RecordCountedOutcome(resumed.Id, _counted, resumed)).AsT0.ShouldBeTrue();
        _result = (await _storage.Read<JobState>(_firstJob.Id)).AsT0;
    }

    [Fact] void should_preserve_both_the_legacy_and_new_ids() => _result.CompletedStepsCounted.ToArray().ShouldEqual(new[] { _legacy, _counted });
    [Fact] void should_preserve_progress() => _result.Progress.SuccessfulSteps.ShouldEqual(2);
}
