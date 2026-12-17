// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Jobs.when_starting;

public class in_another_spelling_of_the_namespace : given.jobs_in_a_storage_with_another_spelling
{
    Task Because() => _jobs.Start<INullJobWithSomeRequest, SomeJobRequest>(_otherSpelling, _id, _request);

    [Fact] void should_start_under_the_stored_spelling() => _job.Received(1).Start(_request);
    [Fact] async Task should_remember_only_the_stored_spelling() =>
        (await _keys.GetKeys(CancellationToken.None)).ShouldEqual([new JobsManagerKey(_key.Scope, _key.Namespace)]);
    [Fact] void should_not_resolve_a_job_under_the_other_spelling() =>
        _factory.DidNotReceive().GetGrain<INullJobWithSomeRequest>(_id, _otherSpelling);
}
