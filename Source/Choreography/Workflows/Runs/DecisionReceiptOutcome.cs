// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs;

/// <summary>
/// What happened to a request to resolve a wait or reconcile an execution.
/// </summary>
public enum DecisionReceiptOutcome
{
    /// <summary>This request's decision was recorded, either now or on an earlier call with the same id.</summary>
    Accepted = 0,

    /// <summary>The same decision was already recorded, but not under this request id.</summary>
    AlreadyDecided = 1,

    /// <summary>A different decision was already recorded.</summary>
    Conflict = 2,

    /// <summary>Nothing was recorded because the request could not be accepted and there was no prior decision.</summary>
    Refused = 3
}
