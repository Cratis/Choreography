// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Choreography.Storage.Specs.Jobs.given;

namespace Cratis.Choreography.Storage.Specs.InMemory.for_JobStepDispatchStorage;

public class when_using_the_dispatch_journal : step_dispatch_contract
{
    readonly JobsStorage _storage = new InMemoryJobsStorage(Substitute.For<IJobTypes>()).GetFor("scope", "namespace");

    protected override IJobStepDispatchStorage Dispatch => _storage.StepDispatch!;

    Task Because() => Exercise();
}
