// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_under_another_spelling;

public class and_storage_holds_its_own_spelling : given.a_manager_under_another_spelling
{
    readonly JobId _id = JobId.New();
    readonly SomeJobRequest _request = new(42);
    Mock<INullJobWithSomeRequest> _localJob;

    void Establish()
    {
        ((ICanonicalNamespaces)_jobsStorage).GetCanonicalNamespace(_managerKey.Scope, _managerKey.Namespace).Returns(_managerKey.Namespace);
        _localJob = AddJob<INullJobWithSomeRequest>(_id);
        _localJob.Setup(job => job.Start(_request)).ReturnsAsync(Result.Success<StartJobError>());
    }

    Task Because() => _manager.Start<INullJobWithSomeRequest, SomeJobRequest>(_id, _request);

    [Fact] void should_start_the_local_job() => _localJob.Verify(job => job.Start(_request), Times.Once);
    [Fact] void should_not_forward_the_start() => _canonicalManager.VerifyNoOtherCalls();
}
