// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Moq;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_under_another_spelling;

public class and_rehydrating : given.a_manager_under_another_spelling
{
    Task Because() => _manager.Rehydrate();

    [Fact] void should_forward_rehydration() => _canonicalManager.Verify(manager => manager.Rehydrate(), Times.Once);
    [Fact] void should_not_read_local_jobs() => _jobStorage.ReceivedCalls().ShouldBeEmpty();
}
