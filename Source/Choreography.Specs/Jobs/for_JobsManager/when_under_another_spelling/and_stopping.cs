// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_under_another_spelling;

public class and_stopping : given.a_manager_under_another_spelling
{
    readonly JobId _id = JobId.New();

    void Establish() => _canonicalManager.Setup(manager => manager.Stop(_id)).ReturnsAsync(Result.Success<StopJobError>());

    Task Because() => _manager.Stop(_id);

    [Fact] void should_forward_the_stop() => _canonicalManager.Verify(manager => manager.Stop(_id), Times.Once);
}
