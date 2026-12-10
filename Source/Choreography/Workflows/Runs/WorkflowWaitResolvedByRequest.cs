// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Waits;

namespace Cratis.Choreography.Workflows.Runs;

/// <summary>
/// Recorded right after <see cref="WorkflowWaitResolved"/> when the decision came with a request id.
/// </summary>
/// <param name="Wait">The <see cref="WorkflowWaitId"/>.</param>
/// <param name="Request">The id of the request that resolved the wait.</param>
public record WorkflowWaitResolvedByRequest(WorkflowWaitId Wait, DecisionRequestId Request);
