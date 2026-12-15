// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// The local outcome of restarting a failed job. This result does not cross a grain boundary.
/// </summary>
public abstract record RestartJobResult
{
    RestartJobResult()
    {
    }

    /// <summary>
    /// Gets whether the job accepted the restart.
    /// </summary>
    public bool IsRestarted => this is Restarted;

    /// <summary>
    /// The job accepted the restart and began a new start attempt.
    /// </summary>
    /// <param name="JobId">The restarted job.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The nested sealed records form the closed set of restart outcomes.")]
    public sealed record Restarted(JobId JobId) : RestartJobResult;

    /// <summary>
    /// No job with this identity exists in the requested scope and namespace.
    /// </summary>
    /// <param name="JobId">The missing job.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The nested sealed records form the closed set of restart outcomes.")]
    public sealed record NotFound(JobId JobId) : RestartJobResult;

    /// <summary>
    /// The stored job type is not available in this release. No job grain was resolved.
    /// </summary>
    /// <param name="JobId">The job identity.</param>
    /// <param name="JobType">The stored type.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The nested sealed records form the closed set of restart outcomes.")]
    public sealed record UnknownJobType(JobId JobId, JobType JobType) : RestartJobResult;

    /// <summary>
    /// The job refused the restart.
    /// </summary>
    /// <param name="JobId">The job identity.</param>
    /// <param name="Error">The job's refusal.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The nested sealed records form the closed set of restart outcomes.")]
    public sealed record Refused(JobId JobId, StartJobError Error) : RestartJobResult;
}
