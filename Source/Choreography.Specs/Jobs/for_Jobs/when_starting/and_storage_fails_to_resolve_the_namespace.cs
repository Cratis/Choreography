// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;

namespace Cratis.Choreography.Jobs.for_Jobs.when_starting;

public class and_storage_fails_to_resolve_the_namespace : given.jobs
{
    readonly InvalidOperationException _refusal = new("The storage could not be reached.");
    ICanonicalNamespaces _namespaces;
    Exception? _error;

    protected override IJobsStorage CreateStorage()
    {
        var storage = Substitute.For<IJobsStorage, ICanonicalNamespaces, IAsyncJobsStorage>();
        _namespaces = (ICanonicalNamespaces)storage;
#pragma warning disable CA2012 // Configuring a substitute: the ValueTask is never consumed.
        ((IAsyncJobsStorage)storage).GetForAsync(_key.Scope, _key.Namespace, Arg.Any<CancellationToken>())
            .Returns(_ => ValueTask.FromException<JobsStorage>(_refusal));
#pragma warning restore CA2012
        return storage;
    }

    async Task Because() => _error = await Record.ExceptionAsync(
        () => _jobs.Start<INullJobWithSomeRequest, SomeJobRequest>(_key, _id, _request));

    [Fact] void should_throw_the_failure() => _error.ShouldEqual(_refusal);

    [Fact] void should_not_ask_for_the_canonical_namespace() =>
        _namespaces.DidNotReceive().GetCanonicalNamespace(Arg.Any<string>(), Arg.Any<string>());
}
