// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// Capabilities that a store provides for unresolvable job window cleanup.
/// </summary>
[Flags]
public enum JobWindowCapabilities
{
    /// <summary>No window capabilities.</summary>
    None = 0,

    /// <summary>Request-free metadata pages with stable ordering and cursor bounds.</summary>
    OrderedSummaries = 1,

    /// <summary>Failure fenced by execution, status, and history count.</summary>
    ConditionalFail = 2,

    /// <summary>Terminal removal fenced by execution and history count.</summary>
    FencedRemoval = 4,

    /// <summary>Persists the status change reason code.</summary>
    ReasonCode = 8
}
