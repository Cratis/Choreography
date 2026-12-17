// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_under_another_spelling;

public class and_the_destination_would_redirect_again : given.a_manager_under_another_spelling
{
    readonly JobId _id = JobId.New();
    readonly SomeJobRequest _request = new(42);
    Mock<INullJobWithSomeRequest> _localJob;
    bool _receivedForward;

    void Establish()
    {
        _localJob = AddJob<INullJobWithSomeRequest>(_id);
        _localJob.Setup(job => job.Start(_request)).ReturnsAsync(Result.Success<StartJobError>());
        _canonicalManager.Setup(manager => manager.Start<INullJobWithSomeRequest, SomeJobRequest>(_id, _request))
            .Returns(StartAtDestination);
    }

    Task Because() => _manager.Start<INullJobWithSomeRequest, SomeJobRequest>(_id, _request);

    [Fact] void should_forward_only_once() =>
        _canonicalManager.Verify(manager => manager.Start<INullJobWithSomeRequest, SomeJobRequest>(_id, _request), Times.Once);
    [Fact] void should_start_the_job_on_the_receiving_manager() =>
        _localJob.Verify(job => job.Start(_request), Times.Once);

    Task<Result<JobId, StartJobError>> StartAtDestination()
    {
        if (_receivedForward)
        {
            return Task.FromResult(Result.Success<JobId, StartJobError>(_id));
        }

        // Simulate a destination that also sees itself as an alias, but let a broken test finish instead of looping.
        _receivedForward = true;
        return _manager.Start<INullJobWithSomeRequest, SomeJobRequest>(_id, _request);
    }
}
