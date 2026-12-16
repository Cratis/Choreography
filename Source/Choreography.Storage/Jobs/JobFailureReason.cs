// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Well-known persisted reasons for job failures.
/// </summary>
public static class JobFailureReason
{
    /// <summary>
    /// A running job's type was not advertised by any host after the configured window.
    /// </summary>
    public const string UnresolvableJobWindow = "unresolvable-job-window";
}
