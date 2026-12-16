// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// Represents stored job metadata that can be read without knowing the job's request type.
/// </summary>
/// <param name="Id">The job identity.</param>
/// <param name="Type">The persisted job type.</param>
/// <param name="Status">The current job status.</param>
/// <param name="Created">When the job was created.</param>
/// <param name="StatusChanges">The number of stored status changes.</param>
/// <param name="LastStatusChangeOccurred">When the last status change occurred, if any.</param>
/// <param name="ExecutionId">The execution identity, or null for a legacy job.</param>
public sealed record JobSummary(JobId Id, JobType Type, JobStatus Status, DateTimeOffset Created, int StatusChanges, DateTimeOffset? LastStatusChangeOccurred, Guid? ExecutionId);
