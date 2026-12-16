// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_resuming;

public class and_measuring_cold_recovery_step_reads(ITestOutputHelper output) : given.a_job_left_running_after_a_resume
{
    string[] _reads = [];

    async Task Because()
    {
        _result = await _job.Resume();
        _reads = [.. _jobStepStorage.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(Storage.Jobs.IJobStepStorage.GetForJob))
            .Select(Describe)];
        output.WriteLine($"cold resume with resumable steps: {_reads.Length} step reads: {string.Join("; ", _reads)}");
    }

    [Fact] void should_read_the_steps_left_to_run_once_and_not_reconcile_every_step() => string.Join("; ", _reads).ShouldEqual("Running+Scheduled+Unknown+Stopped");

    static string Describe(ICall call)
    {
        var statuses = (JobStepStatus[])call.GetArguments()[1];
        return statuses.Length == 0 ? "all steps" : string.Join('+', statuses);
    }
}
