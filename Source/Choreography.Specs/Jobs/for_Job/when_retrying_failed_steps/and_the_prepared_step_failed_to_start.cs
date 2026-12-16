// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;

namespace Cratis.Choreography.Jobs.for_Job.when_retrying_failed_steps;

public class and_the_prepared_step_failed_to_start : for_JobStep.given.a_job_step_left_scheduled_by_a_dead_process
{
    Result<StartJobStepError> _result;

    async Task Establish() => await _jobStep.ReportStatusChange(JobStepStatus.Failed);

    async Task Because() => _result = await _jobStep.Retry(GrainId.Create("job", _jobId.ToString()), 2);

    [Fact]
    async Task should_start_the_next_attempt()
    {
        _result.IsSuccess.ShouldBeTrue();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var performed = await Task.WhenAny(_jobStep.Performed.Task, Task.Delay(TimeSpan.FromSeconds(5), TimeProvider.System, timeout.Token));
        await timeout.CancelAsync();
        performed.ShouldEqual(_jobStep.Performed.Task);
        var reservation = _storage.Persisted[1];
        reservation.Status.ShouldEqual(JobStepStatus.Scheduled);
        reservation.Attempt.ShouldEqual(2);
    }

    void Destroy() => _jobStep.Dispose();
}
