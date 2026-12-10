// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs;

/// <summary>
/// Recorded right after <see cref="WorkflowNodeReconciled"/> when the decision came with a request id.
/// </summary>
/// <param name="Execution">The <see cref="NodeExecutionKey"/>.</param>
/// <param name="Attempt">The <see cref="WorkflowAttempt"/> whose outcome was unknown.</param>
/// <param name="Request">The id of the request that reconciled the execution.</param>
public record WorkflowNodeReconciledByRequest(NodeExecutionKey Execution, WorkflowAttempt Attempt, DecisionRequestId Request);
