// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// A dispatch decision persisted with the job before checkpointing its journal record.
/// </summary>
/// <param name="StepId">The step the decision belongs to.</param>
/// <param name="Attempt">The attempt whose outcome the job applied.</param>
/// <param name="RetryAt">When the next attempt is owed, or null for a final outcome.</param>
public sealed record AppliedJobStepDispatch(JobStepId StepId, int Attempt, DateTimeOffset? RetryAt);
