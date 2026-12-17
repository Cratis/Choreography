// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_Job.when_completing;

[PerFactSpecificationLifecycle]
public class and_clearing_fails_with_a_nested_unsupported_error : given.a_job_ready_to_complete
{
    [Fact]
    public Task should_retry_the_clear_when_unsupported_is_mixed_with_a_timeout() => RetryTheClear(mixed_aggregate: true);

    [Fact]
    public Task should_retry_the_clear_when_unsupported_is_behind_an_unknown_wrapper() => RetryTheClear(mixed_aggregate: false);

    async Task RetryTheClear(bool mixed_aggregate)
    {
        var unsupported = new NotSupportedException();
        _clearFailure = mixed_aggregate
            ? new AggregateException(unsupported, new TimeoutException())
            : new InvalidOperationException("The clear failed", unsupported);
        _failClears = true;

        await _job.Resume();
        _failClears = false;
        await _silo.TimerRegistry.FireAllAsync();

        _clearAttempts.ShouldEqual(2);
    }
}
