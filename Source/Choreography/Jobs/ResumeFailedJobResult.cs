// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// The local outcome of continuing a failed job from its prepared checkpoint. This result does not cross a grain boundary.
/// </summary>
public abstract record ResumeFailedJobResult
{
    ResumeFailedJobResult()
    {
    }

    /// <summary>
    /// Gets whether the job accepted the resume.
    /// </summary>
    public bool IsResumed => this is Resumed;

    /// <summary>
    /// The job accepted the resume and recovered the existing execution.
    /// </summary>
    /// <param name="JobId">The resumed job.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The nested sealed records form the closed set of failed-job resume outcomes.")]
    public sealed record Resumed(JobId JobId) : ResumeFailedJobResult;

    /// <summary>
    /// No job with this identity exists in the requested scope and namespace.
    /// </summary>
    /// <param name="JobId">The missing job.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The nested sealed records form the closed set of failed-job resume outcomes.")]
    public sealed record NotFound(JobId JobId) : ResumeFailedJobResult;

    /// <summary>
    /// The stored job type is not available in this release. No job grain was resolved.
    /// </summary>
    /// <param name="JobId">The job identity.</param>
    /// <param name="JobType">The stored type.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The nested sealed records form the closed set of failed-job resume outcomes.")]
    public sealed record UnknownJobType(JobId JobId, JobType JobType) : ResumeFailedJobResult;

    /// <summary>
    /// The job refused the resume.
    /// </summary>
    /// <param name="JobId">The job identity.</param>
    /// <param name="Error">The job's refusal.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The nested sealed records form the closed set of failed-job resume outcomes.")]
    public sealed record Refused(JobId JobId, ResumeJobError Error) : ResumeFailedJobResult;
}
