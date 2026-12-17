// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;

namespace Cratis.Choreography.Storage.Sql.Jobs;

internal class JobStepDispatch
{
    public Guid JobId { get; set; }
    public Guid ExecutionId { get; set; }
    public Guid StepId { get; set; }
    public int Attempt { get; set; }
    public int Stage { get; set; }
    public bool Confirmed { get; set; }
    public JobStepDispatchOutcome? Outcome { get; set; }
    public JobStepDispatchOutcome? PreviousOutcome { get; set; }
    public string? Result { get; set; }
    public bool Counted { get; set; }
}
