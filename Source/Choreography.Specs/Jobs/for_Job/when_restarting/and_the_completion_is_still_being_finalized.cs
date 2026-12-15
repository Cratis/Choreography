// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Reflection;

namespace Cratis.Choreography.Jobs.for_Job.when_restarting;

public class and_the_completion_is_still_being_finalized : given.the_job
{
    Cratis.Monads.Result<StartJobError> _restart;

    void Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.Request = new given.SomeRequest();
        typeof(Job<given.SomeRequest, given.SomeJobState>)
            .GetField("_completionRetryTimer", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(_job, Substitute.For<IGrainTimer>());
    }

    async Task Because() => _restart = await _job.Restart();

    [Fact] void should_refuse_while_the_completion_is_pending() => ((StartJobError)_restart).ShouldEqual(StartJobError.CompletionPending);
    [Fact] void should_leave_the_failed_status() => _job.CurrentState.Status.ShouldEqual(JobStatus.Failed);
}
