// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Jobs.when_stopping;

public class in_another_spelling_of_the_namespace : given.jobs_in_a_storage_with_another_spelling
{
    StopJobResult _result;

    async Task Because() => _result = await _jobs.Stop(_otherSpelling, _id);

    [Fact] void should_report_the_stopped_identity() => _result.ShouldEqual(new StopJobResult.Stopped(_id));
    [Fact] void should_stop_the_job_under_the_stored_spelling() => _job.Received(1).Stop();
}
