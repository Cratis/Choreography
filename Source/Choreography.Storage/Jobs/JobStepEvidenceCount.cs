// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs.Stages;

namespace Cratis.Choreography.Storage.Jobs;

/// <summary>
/// The planned and successfully completed step counts of one stage of an execution.
/// </summary>
/// <param name="Stage">The <see cref="JobStepStage"/> the counts are for.</param>
/// <param name="Planned">The number of steps recorded in the plan of the stage.</param>
/// <param name="Succeeded">The number of those steps that have a durable success marker.</param>
public record JobStepEvidenceCount(JobStepStage Stage, int Planned, int Succeeded);
