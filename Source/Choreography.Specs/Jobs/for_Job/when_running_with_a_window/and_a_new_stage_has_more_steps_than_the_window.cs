// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Moq;

namespace Cratis.Choreography.Jobs.for_Job.when_running_with_a_window;

public class and_a_new_stage_has_more_steps_than_the_window : when_running_in_stages.given.a_job_with_three_stages
{
    bool _secondStepStartedBeforeTheFirstReported;
    bool _firstStepIsReporting;

    void Establish()
    {
        _job.Window = 1;
        _secondStepB.Setup(step => step.Start(It.IsAny<GrainId>()))
            .Callback(() => _secondStepStartedBeforeTheFirstReported = !_firstStepIsReporting)
            .ReturnsAsync(Result<StartJobStepError>.Failed(StartJobStepError.AlreadyStarted));
    }

    async Task Because()
    {
        await _job.Start(new());
        await Succeed(_first);
        _firstStepIsReporting = true;
        await Succeed(_secondA);
    }

    [Fact]
    void should_refill_in_stage_order_without_starting_the_following_stage()
    {
        _secondStepStartedBeforeTheFirstReported.ShouldBeFalse();
        ShouldHaveStarted(_secondStepA);
        ShouldHaveStarted(_secondStepB);
        ShouldNotHaveStarted(_thirdStep);
    }
}
