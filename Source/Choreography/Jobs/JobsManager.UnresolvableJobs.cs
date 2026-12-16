// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Jobs;

public partial class JobsManager
{
    const int MaxUnresolvableFailurePages = 50;
    const int MaxUnresolvableWarningPages = 4;
    static readonly JobStatus[] _failUnresolvableStatuses = [JobStatus.PreparingJob];
    static readonly JobStatus[] _failUnresolvableRunningStatuses = [JobStatus.Running];
    static readonly JobStatus[] _warnUnresolvableStatuses = [JobStatus.PreparingSteps, JobStatus.Running, JobStatus.StartingSteps];
    ((DateTimeOffset Created, JobId Id)? After, (DateTimeOffset Created, JobId Id) Through)? _unresolvableRunningSweep;
    bool _warnedAboutUnsupportedWindow;

    async Task CleanupUnresolvableJobs(JobsOptions cleanupOptions)
    {
        var timeout = cleanupOptions.UnresolvableJobTimeout;
        var window = cleanupOptions.UnresolvableJobWindow;
        var preparingJobCleanupEnabled = timeout > TimeSpan.Zero;
        if (!preparingJobCleanupEnabled && window <= TimeSpan.Zero)
        {
            return;
        }
        if (_jobTypeCoverage is not { } coverage)
        {
            return;
        }

        using var scope = logger.BeginJobsManagerScope(_key);
        var pageSize = Math.Max(1, cleanupOptions.MaxTerminalJobsPerCleanup);
        if (preparingJobCleanupEnabled)
        {
            var (_, limitReached) = await ScanUnresolvableJobs(
                new JobQuery { Statuses = _failUnresolvableStatuses, Take = pageSize },
                MaxUnresolvableFailurePages,
                summary => InspectUnresolvablePreparingJob(summary, timeout, coverage));
            if (limitReached)
            {
                logger.UnresolvableJobFailureScanLimitReached(MaxUnresolvableFailurePages);
            }
        }

        await ScanUnresolvableResumableJobs(cleanupOptions, pageSize, coverage);
    }

    async Task ScanUnresolvableResumableJobs(JobsOptions cleanupOptions, int pageSize, IJobTypeCoverage coverage)
    {
        var warn = cleanupOptions.UnresolvableJobTimeout > TimeSpan.Zero;
        var window = await GetSupportedUnresolvableWindow(cleanupOptions.UnresolvableJobWindow);
        var runningCleanupEnabled = window > TimeSpan.Zero;
        if (!warn && !runningCleanupEnabled)
        {
            return;
        }

        var query = new JobQuery { Statuses = warn ? _warnUnresolvableStatuses : _failUnresolvableRunningStatuses, Take = pageSize };
        HashSet<JobId>? warned = warn ? [] : null;
        Task Inspect(JobSummary summary) => InspectUnresolvableResumableJob(summary, window, coverage, warned);
        if (runningCleanupEnabled)
        {
            await AdvanceUnresolvableRunningSweep(query, Inspect);
        }
        else
        {
            _unresolvableRunningSweep = null;
            await ScanUnresolvableJobs(query, MaxUnresolvableWarningPages, Inspect);
        }
    }

    async Task AdvanceUnresolvableRunningSweep(JobQuery query, Func<JobSummary, Task> inspect)
    {
        var end = _unresolvableRunningSweep?.Through ?? await ReadSummaryEnd(query.Statuses);
        if (end is not { } through)
        {
            return;
        }

        query = query with { After = _unresolvableRunningSweep?.After, Through = through };
        var (next, _) = await ScanUnresolvableJobs(query, MaxUnresolvableWarningPages, inspect);
        _unresolvableRunningSweep = next is null ? null : (next, through);
    }

    async Task<(DateTimeOffset Created, JobId Id)?> ReadSummaryEnd(IReadOnlyCollection<JobStatus> statuses)
    {
        // Snapshot the final key, not the row: the row may leave this status set before a later tick.
        var result = await _jobStorage!.GetJobSummaries(new JobQuery { Statuses = statuses, Take = 1, NewestFirst = true });
        if (result.TryGetResult(out var summaries) && summaries.Count > 0)
        {
            return (summaries[0].Created, summaries[0].Id);
        }
        LogSummaryReadError(result);
        return null;
    }

    void LogSummaryReadError(Catch<IImmutableList<JobSummary>> result)
    {
        if (result.TryGetException(out var exception) && exception is not NotSupportedException)
        {
            logger.FailedToGetJobsForCleanup(exception);
        }
    }

    async Task<TimeSpan> GetSupportedUnresolvableWindow(TimeSpan window)
    {
        if (window <= TimeSpan.Zero || await GetFencedTerminalRemovalSupport() is true)
        {
            return window;
        }
        if (_supportsFencedTerminalRemoval is false && !_warnedAboutUnsupportedWindow)
        {
            logger.UnresolvableJobWindowRequiresFencedTerminalRemoval();
            _warnedAboutUnsupportedWindow = true;
        }
        return TimeSpan.Zero;
    }

    async Task<((DateTimeOffset Created, JobId Id)? Next, bool LimitReached)> ScanUnresolvableJobs(
        JobQuery query, int pageLimit, Func<JobSummary, Task> inspect)
    {
        for (var page = 0; page < pageLimit; page++)
        {
            var result = await _jobStorage!.GetJobSummaries(query);
            if (!result.TryGetResult(out var summaries))
            {
                LogSummaryReadError(result);
                return (query.After, false);
            }

            foreach (var summary in summaries)
            {
                await inspect(summary);
            }

            if (summaries.Count < query.Take)
            {
                return (null, false);
            }
            var last = summaries[^1];
            var next = (last.Created, last.Id);
            if (next == query.Through || next == query.After)
            {
                return (null, false);
            }
            query = query with { After = next };
        }
        return (query.After, true);
    }

    async Task InspectUnresolvablePreparingJob(JobSummary summary, TimeSpan timeout, IJobTypeCoverage coverage)
    {
        if (summary.Status != JobStatus.PreparingJob)
        {
            return;
        }

        var age = GetJobAge(summary);
        if (age >= timeout && !jobTypes.GetClrTypeFor(summary.Type).IsSuccess)
        {
            await TryFailUnresolvableJob(summary, age, coverage, _failUnresolvableStatuses);
        }
    }

    async Task InspectUnresolvableResumableJob(JobSummary summary, TimeSpan window, IJobTypeCoverage coverage, HashSet<JobId>? warned)
    {
        if (warned?.Contains(summary.Id) is true || jobTypes.GetClrTypeFor(summary.Type).IsSuccess)
        {
            return;
        }

        if (await TryFailUnresolvableRunningJob(summary, window, coverage))
        {
            return;
        }

        if (warned is not null && await coverage.IsAdvertised(summary.Type) is not true)
        {
            warned.Add(summary.Id);
            logger.WaitingForHostThatKnowsJobType(summary.Id, summary.Type, summary.Status);
        }
    }

    async Task<bool> TryFailUnresolvableRunningJob(JobSummary summary, TimeSpan window, IJobTypeCoverage coverage)
    {
        if (summary.Status is not JobStatus.Running || window <= TimeSpan.Zero)
        {
            return false;
        }

        // ResumeFailed requires a stamped execution and completed dispatch initialization.
        if (summary.ExecutionId is null || !summary.HasRunningCheckpoint)
        {
            return false;
        }

        var age = GetJobAge(summary);
        return age >= window && await TryFailUnresolvableJob(summary, age, coverage, _failUnresolvableRunningStatuses);
    }

    TimeSpan GetJobAge(JobSummary summary) => _timeProvider.GetUtcNow() - (summary.LastStatusChangeOccurred ?? summary.Created);

    async Task<bool> TryFailUnresolvableJob(JobSummary summary, TimeSpan age, IJobTypeCoverage coverage, JobStatus[] expectedStatuses)
    {
        if (await coverage.IsAdvertised(summary.Type) is not false)
        {
            return false;
        }

        var change = new JobStatusChanged
        {
            Status = JobStatus.Failed,
            Occurred = _timeProvider.GetUtcNow(),
            ExceptionMessages = [JobSummary.UnresolvableJobFailureMessage(summary.Type)]
        };

        // Recheck just before the conditional write. Orleans membership and storage cannot share a transaction.
        if (await coverage.IsAdvertised(summary.Type) is not false)
        {
            return false;
        }

        var failed = await _jobStorage!.TryFailJob(summary.Id, summary.ExecutionId, expectedStatuses, summary.StatusChanges, change);
        if (failed.TryGetException(out var exception))
        {
            logger.UnknownError(exception, summary.Id);
        }
        if (!failed.TryGetResult(out var applied) || !applied)
        {
            return false;
        }

        logger.FailingUnresolvableJob(summary.Id, summary.Type, age);
        return true;
    }
}
