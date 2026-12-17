// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;

namespace Cratis.Choreography.Jobs.for_Jobs.when_starting;

public class and_the_scope_or_namespace_is_unset : given.jobs
{
    readonly JobKey[] _unsetKeys = [new("studio", null!), new("studio", ""), new(null!, "tenant-a"), new("", "tenant-a")];

    protected override IJobsStorage CreateStorage()
    {
        var storage = Substitute.For<IJobsStorage, ICanonicalNamespaces>();
        ((ICanonicalNamespaces)storage).GetCanonicalNamespace(Arg.Any<string>(), Arg.Any<string>())
            .Returns(_ => throw new InvalidOperationException("An unset key must not be resolved."));
        return storage;
    }

    void Establish()
    {
        foreach (var key in _unsetKeys)
        {
            _factory.GetGrain<INullJobWithSomeRequest>(_id, key).Returns(_job);
        }
    }

    async Task Because()
    {
        foreach (var key in _unsetKeys)
        {
            await _jobs.Start<INullJobWithSomeRequest, SomeJobRequest>(key, _id, _request);
        }
    }

    [Fact] void should_start_jobs_without_resolving_an_unset_key() => _job.Received(_unsetKeys.Length).Start(_request);
}
