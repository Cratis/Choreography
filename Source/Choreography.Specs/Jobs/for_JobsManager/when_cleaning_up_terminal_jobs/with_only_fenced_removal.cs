// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Jobs.for_JobsManager.when_cleaning_up_terminal_jobs;

public class with_only_fenced_removal : given.a_job_that_resumes_and_fails_during_removal
{
    protected override bool HasWindowStorage => true;

    protected override JobWindowCapabilities WindowCapabilities => JobWindowCapabilities.FencedRemoval;

    Task Because() => _manager.CleanupDeadJobs();

    [Fact]
    void should_keep_the_newly_failed_job_in_the_same_execution() => VerifyNewFailureIsKept();
}
