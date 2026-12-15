// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Jobs.when_restarting;

public class and_the_job_refuses : given.jobs
{
    RestartJobResult _result;
    void Establish() => _job.Restart().Returns(Task.FromResult(Result.Failed<StartJobError>(StartJobError.StepsMayHaveRun)));
    async Task Because() => _result = await _jobs.Restart(_key, _id);

    [Fact] void should_preserve_the_refusal() => _result.ShouldEqual(new RestartJobResult.Refused(_id, StartJobError.StepsMayHaveRun));
    [Fact] void should_not_report_restarted() => _result.IsRestarted.ShouldBeFalse();
}
