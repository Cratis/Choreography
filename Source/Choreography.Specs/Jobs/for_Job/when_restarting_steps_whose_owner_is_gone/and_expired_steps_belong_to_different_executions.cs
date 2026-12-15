// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_restarting_steps_whose_owner_is_gone;

public class and_expired_steps_belong_to_different_executions : given.a_job_with_leases
{
    void Establish()
    {
        StoredJobStep(_stepIds[0]).ExecutionStamp = Guid.NewGuid();
        foreach (var stepId in _stepIds)
        {
            StoredJobStep(stepId).Lease = LeaseFor("silo-gone", TimeSpan.FromMinutes(10));
        }
        _job.ActiveSiloAddresses = new HashSet<string>();
    }

    Task Because() => _job.RunWatchdog();

    [Fact] void should_not_restart_the_step_from_an_earlier_execution() => StartsOf(0).ShouldEqual(1);
    [Fact] void should_restart_the_unstamped_step_that_may_belong_to_this_execution() => StartsOf(1).ShouldEqual(2);
}
