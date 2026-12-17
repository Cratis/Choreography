// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_Jobs.when_starting;

public class and_the_storage_keeps_spellings_apart : given.jobs
{
    readonly JobKey _otherSpelling = new("studio", "TENANT-A");

    protected override IJobsStorage CreateStorage()
    {
        var storage = base.CreateStorage();
        storage.GetFor(_otherSpelling.Scope, _otherSpelling.Namespace).Returns(new JobsStorage(_storage, Substitute.For<IJobStepStorage>()));
        return storage;
    }

    void Establish()
    {
        _factory.GetGrain<INullJobWithSomeRequest>(_id, _otherSpelling).Returns(_job);
        _factory.ClearReceivedCalls();
    }

    Task Because() => _jobs.Start<INullJobWithSomeRequest, SomeJobRequest>(_otherSpelling, _id, _request);

    [Fact] void should_resolve_the_job_under_the_requested_spelling() =>
        _factory.Received(1).GetGrain<INullJobWithSomeRequest>(_id, _otherSpelling);
}
