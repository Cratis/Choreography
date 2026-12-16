// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_restarting_steps_whose_owner_is_gone;

public class and_a_step_has_already_been_counted_after_reopening : given.a_job_with_leases
{
    async Task Establish()
    {
        _job.CurrentState.Status = JobStatus.Failed;
        _job.CurrentState.StatusChanges.Add(new() { Status = JobStatus.Failed });
        (await _job.ResumeFailed()).IsSuccess.ShouldBeTrue();
        await Succeed(0);

        foreach (var stepId in _stepIds)
        {
            StoredJobStep(stepId).Lease = LeaseFor("silo-gone", TimeSpan.FromMinutes(10));
        }
        _job.ActiveSiloAddresses = new HashSet<string>();
    }

    Task Because() => _job.RunWatchdog();

    [Fact] void should_not_restart_the_counted_step() => StartsOf(0).ShouldEqual(2);
    [Fact] void should_restart_the_unfinished_step() => StartsOf(1).ShouldEqual(3);
}
