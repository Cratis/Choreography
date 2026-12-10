// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Workflows.Adapters;
using Cratis.Choreography.Workflows.Contracts;
using Cratis.Choreography.Workflows.Graphs;

namespace Cratis.Choreography.Workflows.Runs;

/// <summary>
/// The decision actually recorded for a wait or an ambiguous node execution.
/// </summary>
/// <param name="Request">The winning request id, or <see cref="DecisionRequestId.None"/> when none was supplied.</param>
/// <param name="Actor">Who made the decision.</param>
/// <param name="Status">The chosen outcome. A resolved wait is <see cref="WorkflowNodeOutcomeStatus.Succeeded"/>.</param>
/// <param name="Outlet">The outlet the decision took, or <see cref="OutletName.None"/>.</param>
/// <param name="Data">The wait resolution payload or the reconciled execution's output.</param>
public record RecordedDecision(DecisionRequestId Request, WorkflowActor Actor, WorkflowNodeOutcomeStatus Status, OutletName Outlet, WorkflowData Data);
