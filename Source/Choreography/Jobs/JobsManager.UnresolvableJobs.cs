// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Jobs;

public partial class JobsManager
{
    const JobWindowCapabilities RequiredWindowCapabilities = JobWindowCapabilities.OrderedSummaries | JobWindowCapabilities.ConditionalFail | JobWindowCapabilities.FencedRemoval;
    const int MaxUnresolvableFailurePages = 50;
    const int MaxUnresolvableWarningPages = 4;
    static readonly JobStatus[] _failUnresolvableStatuses = [JobStatus.PreparingJob];
    static readonly JobStatus[] _failUnresolvableRunningStatuses = [JobStatus.Running];
    static readonly JobStatus[] _warnUnresolvableStatuses = [JobStatus.PreparingSteps, JobStatus.Running, JobStatus.StartingSteps];
    static int _warnedAboutUnsupportedWindow;
    ((DateTimeOffset Created, JobId Id)? After, (DateTimeOffset Created, JobId Id) Through)? _unresolvableRunningSweep;

    async Task CleanupUnresolvableJobs(JobsOptions cleanupOptions)
    {
        var timeout = cleanupOptions.UnresolvableJobTimeout;
        var windowStore = cleanupOptions.UnresolvableJobWindow > TimeSpan.Zero ? GetWindowSupport(warnIfUnsupported: true) : null;
        var preparingJobCleanupEnabled = timeout > TimeSpan.Zero;
        if (!preparingJobCleanupEnabled && windowStore is null)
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
                _jobStorage!.GetJobSummaries,
                summary => InspectUnresolvablePreparingJob(summary, timeout, coverage));
            if (limitReached)
            {
                logger.UnresolvableJobFailureScanLimitReached(MaxUnresolvableFailurePages);
            }
        }

        await ScanUnresolvableResumableJobs(cleanupOptions, pageSize, coverage, windowStore);
    }

    async Task ScanUnresolvableResumableJobs(JobsOptions cleanupOptions, int pageSize, IJobTypeCoverage coverage, IJobWindowStorage? windowStore)
    {
        var warn = cleanupOptions.UnresolvableJobTimeout > TimeSpan.Zero;
        var window = windowStore is null ? TimeSpan.Zero : cleanupOptions.UnresolvableJobWindow;
        var query = new JobQuery { Statuses = warn ? _warnUnresolvableStatuses : _failUnresolvableRunningStatuses, Take = pageSize };
        HashSet<JobId>? warned = warn ? [] : null;
        if (windowStore is not null)
        {
            await AdvanceUnresolvableRunningSweep(query, windowStore, summary => InspectUnresolvableResumableJob(summary, window, coverage, warned));
        }
        else
        {
            _unresolvableRunningSweep = null;
            await ScanUnresolvableJobs(
                query,
                MaxUnresolvableWarningPages,
                _jobStorage!.GetJobSummaries,
                summary => InspectUnresolvableResumableJob(summary, window, coverage, warned));
        }
    }

    async Task AdvanceUnresolvableRunningSweep(JobQuery query, IJobWindowStorage store, Func<JobSummary, Task> inspect)
    {
        var end = _unresolvableRunningSweep?.Through ?? await ReadSummaryEnd(store, query.Statuses);
        if (end is not { } through)
        {
            return;
        }

        query = query with { After = _unresolvableRunningSweep?.After, Through = through };
        var (next, _) = await ScanUnresolvableJobs(query, MaxUnresolvableWarningPages, store.GetSummaries, inspect);
        _unresolvableRunningSweep = next is null ? null : (next, through);
    }

    async Task<(DateTimeOffset Created, JobId Id)?> ReadSummaryEnd(IJobWindowStorage store, IReadOnlyCollection<JobStatus> statuses)
    {
        // Snapshot the final key, not the row: the row may leave this status set before a later tick.
        var result = await store.GetSummaries(new JobQuery { Statuses = statuses, Take = 1, NewestFirst = true });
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

    IJobWindowStorage? GetWindowSupport(bool warnIfUnsupported = false)
    {
        var store = _jobsStorageForScope?.JobWindow;
        var missing = RequiredWindowCapabilities & ~(store?.Capabilities ?? JobWindowCapabilities.None);
        if (missing == JobWindowCapabilities.None)
        {
            return store;
        }
        if (warnIfUnsupported)
        {
            WarnAboutMissingWindowCapabilities(missing);
        }
        return null;
    }

    void WarnAboutMissingWindowCapabilities(JobWindowCapabilities missing)
    {
        if (logger.IsEnabled(LogLevel.Warning) && Interlocked.Exchange(ref _warnedAboutUnsupportedWindow, 1) == 0)
        {
            logger.UnresolvableJobWindowRequiresCapabilities(missing);
        }
    }

    async Task<((DateTimeOffset Created, JobId Id)? Next, bool LimitReached)> ScanUnresolvableJobs(
        JobQuery query,
        int pageLimit,
        Func<JobQuery, Task<Catch<IImmutableList<JobSummary>>>> readSummaries,
        Func<JobSummary, Task> inspect)
    {
        for (var page = 0; page < pageLimit; page++)
        {
            var result = await readSummaries(query);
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
            await TryFailUnresolvableJob(summary, age, coverage);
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
        return age >= window && await TryFailUnresolvableJob(summary, age, coverage);
    }

    TimeSpan GetJobAge(JobSummary summary) => _timeProvider.GetUtcNow() - (summary.LastStatusChangeOccurred ?? summary.Created);

    async Task<bool> TryFailUnresolvableJob(JobSummary summary, TimeSpan age, IJobTypeCoverage coverage)
    {
        if (await coverage.IsAdvertised(summary.Type) is not false)
        {
            return false;
        }

        var change = new JobStatusChanged
        {
            Status = JobStatus.Failed,
            Occurred = _timeProvider.GetUtcNow(),
            ExceptionMessages = [JobSummary.UnresolvableJobFailureMessage(summary.Type)],
            ReasonCode = summary.Status is JobStatus.Running ? JobFailureReason.UnresolvableJobWindow : null
        };

        // Recheck just before the conditional write. Orleans membership and storage cannot share a transaction.
        if (await coverage.IsAdvertised(summary.Type) is not false)
        {
            return false;
        }

        var failed = await PersistUnresolvableFailure(summary, change);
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

    Task<Catch<bool>> PersistUnresolvableFailure(JobSummary summary, JobStatusChanged change)
    {
        if (change.ReasonCode is null)
        {
            return _jobStorage!.TryFailJob(summary.Id, summary.ExecutionId, _failUnresolvableStatuses, summary.StatusChanges, change);
        }

        return GetWindowSupport()?.TryFail(summary.Id, summary.ExecutionId, _failUnresolvableRunningStatuses, summary.StatusChanges, change)
            ?? Task.FromResult(Catch.Success(false));
    }
}
