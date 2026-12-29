// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Storage.Sql.for_JobStorage.when_asking_whether_a_job_is_gone;

public class with_an_existing_job : given.jobs_in_storage
{
    Catch<bool> _result;
    Task Establish() => WithJobs(ToEntity(_firstJob));
    async Task Because() => _result = await _storage.IsGone(_firstJob.Id);

    [Fact] void should_not_say_that_it_is_gone() => _result.Match(isGone => isGone, _ => true).ShouldBeFalse();
}
