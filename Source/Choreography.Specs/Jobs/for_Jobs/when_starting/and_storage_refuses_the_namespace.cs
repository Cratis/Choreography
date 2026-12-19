// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Jobs.when_starting;

public class and_storage_refuses_the_namespace : given.jobs
{
    ICanonicalNamespaces _namespaces;
    Result<JobId, StartJobError> _result;

    protected override IJobsStorage CreateStorage()
    {
        var storage = Substitute.For<IJobsStorage, ICanonicalNamespaces, IAsyncJobsStorage>();
        _namespaces = (ICanonicalNamespaces)storage;
#pragma warning disable CA2012 // Configuring a substitute: the ValueTask is never consumed.
        ((IAsyncJobsStorage)storage).GetForAsync(_key.Scope, _key.Namespace, Arg.Any<CancellationToken>())
            .Returns(_ => ValueTask.FromException<JobsStorage>(new Refused(_key.Scope, _key.Namespace)));
#pragma warning restore CA2012
        return storage;
    }

    async Task Because() => _result = await _jobs.Start<INullJobWithSomeRequest, SomeJobRequest>(_key, _id, _request);

    [Fact] void should_report_the_refusal() => _result.AsT1.ShouldEqual(StartJobError.NamespaceRefused);

    [Fact] void should_not_ask_for_the_canonical_namespace() =>
        _namespaces.DidNotReceive().GetCanonicalNamespace(Arg.Any<string>(), Arg.Any<string>());

    sealed class Refused(string scope, string @namespace) : NamespaceRefused(scope, @namespace, "The storage refused the namespace.");
}
