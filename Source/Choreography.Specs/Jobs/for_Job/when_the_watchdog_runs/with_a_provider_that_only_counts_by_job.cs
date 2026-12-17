// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.Logging;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_Job.when_the_watchdog_runs;

public class with_a_provider_that_only_counts_by_job : given.a_running_job_with_steps
{
    protected override ILogger<Job<given.SomeRequest, given.SomeJobState>> JobLogger { get; } = Substitute.For<ILogger<Job<given.SomeRequest, given.SomeJobState>>>();

    protected override IJobStepStorage CreateStepStorage() => new OlderProvider(_jobStepStorage);

    void Establish() => JobLogger.IsEnabled(LogLevel.Warning).Returns(true);

    async Task Because()
    {
        await _job.RunWatchdog();
        await _job.RunWatchdog();
    }

    [Fact] void should_warn_once() => JobLogger.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(ILogger.Log) && call.GetArguments()[0] is LogLevel.Warning).ShouldEqual(1);

    sealed class OlderProvider(IJobStepStorage inner) : for_UnstampedStepRemoval.given.StepStorageBase, IJobStepStorage
    {
        public Task<Catch<IReadOnlyDictionary<JobStepStatus, int>>> CountByStatus(JobId jobId) =>
            Task.FromResult(Catch.Success<IReadOnlyDictionary<JobStepStatus, int>>(new Dictionary<JobStepStatus, int> { [JobStepStatus.Running] = 2 }));

        public override Task<Catch<IImmutableList<JobStepState>>> GetForJob(JobId jobId, params JobStepStatus[] statuses) =>
            inner.GetForJob(jobId, statuses);
    }
}
