// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage;
using Moq;
using Orleans.TestKit;

namespace Cratis.Choreography.Jobs.for_JobsManager.given;

public class a_manager_under_another_spelling : the_manager
{
    protected Mock<IJobsManager> _canonicalManager;

    protected override JobsManagerKey CreateManagerKey() => new("event-store", "NAMESPACE");

    protected override IJobsStorage CreateJobsStorage()
    {
        var storage = Substitute.For<IJobsStorage, ICanonicalNamespaces>();
        var namespaces = (ICanonicalNamespaces)storage;
        namespaces.GetCanonicalNamespace(Arg.Any<string>(), Arg.Any<string>()).Returns(call => call.ArgAt<string>(1));
        namespaces.GetCanonicalNamespace("event-store", "NAMESPACE").Returns("namespace");
        return storage;
    }

    protected override void BeforeActivation() =>
        _canonicalManager = _silo.AddProbe<IJobsManager>(0, new JobsManagerKey("event-store", "namespace"));
}
