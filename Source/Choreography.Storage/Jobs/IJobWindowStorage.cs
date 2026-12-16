// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// Optional storage contract for the unresolvable job window.
/// </summary>
public interface IJobWindowStorage
{
    /// <summary>
    /// Gets the capabilities this store guarantees.
    /// </summary>
    JobWindowCapabilities Capabilities { get; }

    /// <summary>
    /// Reads request-free metadata, including unregistered types, bounded and ordered by creation time and job ID.
    /// </summary>
    /// <param name="query">The filters, page limit, cursor bounds and order. Reversing the order does not reverse the bounds.</param>
    /// <returns>The matching page or a storage error.</returns>
    Task<Catch<IImmutableList<JobSummary>>> GetSummaries(JobQuery query);

    /// <summary>
    /// Appends failure without changing the execution or checkpoint if the observed state still matches.
    /// </summary>
    /// <param name="jobId">The job to fail.</param>
    /// <param name="expectedExecutionId">The observed execution ID.</param>
    /// <param name="expectedStatuses">The statuses from which failure is allowed.</param>
    /// <param name="expectedStatusChanges">The observed history count.</param>
    /// <param name="change">The failure status change.</param>
    /// <returns>Whether the failure was applied, or a storage error.</returns>
    Task<Catch<bool>> TryFail(JobId jobId, Guid? expectedExecutionId, JobStatus[] expectedStatuses, int expectedStatusChanges, JobStatusChanged change);

    /// <summary>
    /// Removes a terminal job only if the observed execution, creation cutoff and history match.
    /// </summary>
    /// <param name="jobId">The job to remove.</param>
    /// <param name="expectedExecutionId">The observed execution ID.</param>
    /// <param name="createdBefore">The exclusive creation cutoff, or null for no cutoff.</param>
    /// <param name="expectedStatusChanges">The observed history count.</param>
    /// <returns>Whether the job was removed, or a storage error.</returns>
    Task<Catch<bool>> TryRemoveTerminal(JobId jobId, Guid? expectedExecutionId, DateTimeOffset? createdBefore, int expectedStatusChanges);
}
