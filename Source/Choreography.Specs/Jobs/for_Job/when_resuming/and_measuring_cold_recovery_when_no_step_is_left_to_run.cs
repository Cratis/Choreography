// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_resuming;

public class and_measuring_cold_recovery_when_no_step_is_left_to_run(ITestOutputHelper output) : given.a_job_left_running
{
    string[] _reads = [];

    void Establish()
    {
        StoredJobStep(_unfinishedId).Status = JobStepStatus.CompletedSuccessfully;
        StoredJobStep(_stoppedId).Status = JobStepStatus.CompletedSuccessfully;
    }

    async Task Because()
    {
        _result = await _job.Resume();
        _reads = [.. _jobStepStorage.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(Storage.Jobs.IJobStepStorage.GetForJob))
            .Select(Describe)];
        output.WriteLine($"cold resume with nothing left: {_reads.Length} step reads: {string.Join("; ", _reads)}");
    }

    [Fact] void should_report_the_reads() => string.Join("; ", _reads).ShouldEqual("Scheduled+Running+Unknown; all steps");

    static string Describe(ICall call)
    {
        var statuses = (JobStepStatus[])call.GetArguments()[1];
        return statuses.Length == 0 ? "all steps" : string.Join('+', statuses);
    }
}
