// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_JobsManager.when_under_another_spelling;

public class and_the_cleanup_timer_fires : given.a_manager_under_another_spelling
{
    Task Because() => _silo.TimerRegistry.FireAllAsync();

    [Fact] void should_not_sweep_local_jobs() => _jobStorage.ReceivedCalls().ShouldBeEmpty();
    [Fact] void should_not_forward_the_tick() => _canonicalManager.VerifyNoOtherCalls();
}
