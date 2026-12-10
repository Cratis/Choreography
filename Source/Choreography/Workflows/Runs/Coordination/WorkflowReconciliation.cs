// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs.Coordination;

/// <summary>
/// The recorded reconciliation of an ambiguous node execution.
/// </summary>
/// <param name="Attempt">The attempt whose outcome was unknown.</param>
/// <param name="Actor">Who reconciled the execution.</param>
/// <param name="Request">The request that reconciled the execution, if supplied.</param>
public record WorkflowReconciliation(WorkflowAttempt Attempt, WorkflowActor Actor, DecisionRequestId Request);
