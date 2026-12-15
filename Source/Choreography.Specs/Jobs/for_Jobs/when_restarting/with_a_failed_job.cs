// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Jobs.when_restarting;

public class with_a_failed_job : given.jobs
{
    RestartJobResult _result;
    void Establish() => _job.Restart().Returns(Task.FromResult(Result.Success<StartJobError>()));
    async Task Because() => _result = await _jobs.Restart(_key, _id);

    [Fact] void should_report_the_restarted_identity() => _result.ShouldEqual(new RestartJobResult.Restarted(_id));
    [Fact] void should_report_restarted() => _result.IsRestarted.ShouldBeTrue();
}
