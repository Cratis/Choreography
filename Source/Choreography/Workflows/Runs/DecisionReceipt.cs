// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Workflows.Runs;

/// <summary>
/// The answer to a request to resolve a wait or reconcile an ambiguous node execution.
/// </summary>
/// <param name="Outcome">What happened to the request.</param>
/// <param name="Request">The caller's request id.</param>
/// <param name="Winner">The recorded decision, or null if the request was refused.</param>
public record DecisionReceipt(DecisionReceiptOutcome Outcome, DecisionRequestId Request, RecordedDecision? Winner);
