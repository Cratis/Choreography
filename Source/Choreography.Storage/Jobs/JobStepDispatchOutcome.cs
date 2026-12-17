// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// The durable result of dispatching a step attempt.
/// </summary>
public enum JobStepDispatchOutcome
{
    /// <summary>
    /// The step ran successfully.
    /// </summary>
    Succeeded = 0,

    /// <summary>
    /// The step ran but failed.
    /// </summary>
    Failed = 1,

    /// <summary>
    /// The step positively confirmed that no work was launched.
    /// </summary>
    NotLaunched = 2,

    /// <summary>
    /// The result exceeded the journal's storage limit. This attempt failed permanently, without a payload.
    /// </summary>
    ResultTooLarge = 3
}
