// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Jobs.given;

public class jobs_in_a_storage_with_another_spelling : jobs
{
    protected readonly JobKey _otherSpelling = new("studio", "TENANT-A");
    protected INullJobWithSomeRequest _otherJob;

    protected override IJobsStorage CreateStorage()
    {
        var storage = Substitute.For<IJobsStorage, ICanonicalNamespaces>();
        var namespaces = (ICanonicalNamespaces)storage;
        namespaces.GetCanonicalNamespace(Arg.Any<string>(), Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
        namespaces.GetCanonicalNamespace("studio", "TENANT-A").Returns("tenant-a");
        storage.GetFor("studio", "TENANT-A").Returns(_ => storage.GetFor("studio", "tenant-a"));
        return storage;
    }

    void Establish()
    {
        _otherJob = Substitute.For<INullJobWithSomeRequest>();
        _otherJob.Start(_request).Returns(Task.FromResult(Result.Success<StartJobError>()));
        _otherJob.Stop().Returns(Task.FromResult(Result.Failed(StopJobError.JobIsNotRunning)));
        _factory.GetGrain<INullJobWithSomeRequest>(_id, _otherSpelling).Returns(_otherJob);
        _factory.GetGrain(typeof(INullJobWithSomeRequest), _id, _otherSpelling).Returns(_otherJob);
        _factory.ClearReceivedCalls();
    }
}
