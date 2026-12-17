// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_restarting_steps_whose_owner_is_gone;

public class and_the_step_belongs_to_an_earlier_execution : given.a_job_with_leases
{
    void Establish()
    {
        _job.CurrentState.ExecutionId = Guid.NewGuid();
        var expired = StoredJobStep(_stepIds[0]);
        expired.ExecutionStamp = Guid.NewGuid();
        expired.Lease = LeaseFor("silo-gone", TimeSpan.FromMinutes(10));
        StoredJobStep(_stepIds[1]).Lease = LeaseFor("silo-alive", TimeSpan.FromSeconds(5));
        _job.ActiveSiloAddresses = new HashSet<string> { "silo-alive" };
        CountStepsInStorage((JobStepStatus.Running, 1));
    }

    Task Because() => _job.RunWatchdog();

    [Fact] void should_not_restart_it() => _steps[0].Verify(step => step.Start(It.IsAny<GrainId>()), Times.Once);
}
