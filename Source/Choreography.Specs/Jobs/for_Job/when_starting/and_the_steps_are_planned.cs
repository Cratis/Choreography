// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_starting;

public class and_the_steps_are_planned : given.a_running_job_with_success_evidence
{
    [Fact] void should_ask_for_support_from_the_silos_of_the_step_classes_too() =>
        _evidenceSupport!.Received().IsSupportedByEverySilo(Arg.Any<GrainType>(), Arg.Is<IReadOnlyCollection<Type>>(types => types.Contains(typeof(given.ISomeJobStep))));
}
