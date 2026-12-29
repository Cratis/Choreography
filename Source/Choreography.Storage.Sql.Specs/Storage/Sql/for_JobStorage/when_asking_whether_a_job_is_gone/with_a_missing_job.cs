// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Storage.Sql.for_JobStorage.when_asking_whether_a_job_is_gone;

public class with_a_missing_job : given.jobs_in_storage
{
    Catch<bool> _result;
    async Task Because() => _result = await _storage.IsGone(JobId.New());

    [Fact] void should_say_that_it_is_gone() => _result.Match(isGone => isGone, _ => false).ShouldBeTrue();
}
