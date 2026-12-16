// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Microsoft.EntityFrameworkCore;

namespace Cratis.Choreography.Storage.Sql.Jobs;

/// <summary>
/// Pages the request-free job summary projection.
/// </summary>
static class JobSummaryPaging
{
    /// <summary>
    /// Reads the bounded summary page using database ordering.
    /// </summary>
    /// <param name="jobs">The projected job metadata.</param>
    /// <param name="query">The page bounds and order.</param>
    /// <returns>The selected rows.</returns>
    internal static Task<List<Job>> GetPage(IQueryable<Job> jobs, JobQuery query)
    {
        jobs = ApplyBounds(jobs, query);
        jobs = query.NewestFirst
            ? jobs.OrderByDescending(job => job.Created).ThenByDescending(job => job.Id)
            : jobs.OrderBy(job => job.Created).ThenBy(job => job.Id);
        if (query.Take > 0)
        {
            jobs = jobs.Take(query.Take);
        }

        return jobs.ToListAsync();
    }

    /// <summary>
    /// Reads the bounded SQLite page, comparing creation instants rather than their stored text representations.
    /// </summary>
    /// <param name="jobs">The jobs in the selected status and type scope.</param>
    /// <param name="projection">The job metadata projection.</param>
    /// <param name="query">The page bounds and order.</param>
    /// <returns>The selected rows.</returns>
    internal static async Task<List<Job>> GetPageOnSqlite(IQueryable<Job> jobs, IQueryable<Job> projection, JobQuery query)
    {
        var keys = await jobs.Select(job => new { job.Id, job.Created }).ToListAsync();
        var matching = keys.Where(key => WithinBounds((key.Created, key.Id), query));

        var ordered = query.NewestFirst
            ? matching.OrderByDescending(key => key.Created).ThenByDescending(key => key.Id)
            : matching.OrderBy(key => key.Created).ThenBy(key => key.Id);
        var ids = ordered.Take(query.Take > 0 ? query.Take : int.MaxValue).Select(key => key.Id).ToArray();
        if (ids.Length == 0)
        {
            return [];
        }
        var rows = await projection.Where(job => ids.Contains(job.Id)).ToListAsync();
        var byId = rows.ToDictionary(row => row.Id);
        return ids.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
    }

    static bool WithinBounds((DateTimeOffset Created, Guid Id) key, JobQuery query) =>
        (query.CreatedBefore is null || key.Created < query.CreatedBefore) &&
        (query.After is not { } after || key.CompareTo((after.Created, after.Id.Value)) > 0) &&
        (query.Through is not { } through || key.CompareTo((through.Created, through.Id.Value)) <= 0);

    static IQueryable<Job> ApplyBounds(IQueryable<Job> jobs, JobQuery query)
    {
        if (query.CreatedBefore is { } cutoff)
        {
            jobs = jobs.Where(job => job.Created < cutoff);
        }

        if (query.After is { } after)
        {
            jobs = jobs.Where(job => job.Created > after.Created || (job.Created == after.Created && job.Id.CompareTo(after.Id.Value) > 0));
        }

        if (query.Through is { } through)
        {
            jobs = jobs.Where(job => job.Created < through.Created || (job.Created == through.Created && job.Id.CompareTo(through.Id.Value) <= 0));
        }

        return jobs;
    }
}
