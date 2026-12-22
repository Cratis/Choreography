// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography;

/// <summary>
/// Holds well known constants related to grain storage.
/// </summary>
public static class WellKnownGrainStorageProviders
{
    /// <summary>
    /// The name of the storage provider used for jobs.
    /// </summary>
    public const string Jobs = "jobs";

    /// <summary>
    /// The name of the storage provider used for job steps.
    /// </summary>
    public const string JobSteps = "job-steps";

    /// <summary>
    /// The name of the storage provider used for the facts of workflow runs.
    /// </summary>
    public const string Workflows = "workflows";

    /// <summary>
    /// The name of the storage provider used for recorded state machine entries.
    /// </summary>
    public const string StateMachineEntries = "state-machine-entries";
}
