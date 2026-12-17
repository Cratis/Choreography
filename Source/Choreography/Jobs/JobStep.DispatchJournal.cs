// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Text.Json;
using Cratis.Choreography.Serialization;
using Cratis.Choreography.Storage;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.DependencyInjection;

namespace Cratis.Choreography.Jobs;

public abstract partial class JobStep<TRequest, TResult, TState>
{
    IJobStepDispatchStorage DispatchJournal()
    {
        _ = this.GetPrimaryKey(out var extension);
        var key = (JobStepKey)extension!;
        return ServiceProvider.GetRequiredService<IJobsStorage>().GetFor(key.Scope, key.Namespace).StepDispatch
            ?? throw new InvalidOperationException("The step dispatch journal is unavailable.");
    }

    async Task<bool> CanLaunch(JobStepDispatchIdentity identity)
    {
        if (State.ExecutionStamp != identity.Execution)
        {
            return false;
        }
        var read = await DispatchJournal().ReadStep(JobId, identity.Execution, JobStepId);
        read.RethrowError();
        return read.AsT0 is { Outcome: null } record && record.Attempt == identity.Attempt;
    }

    async Task<bool> CanReopenJournaledAttempt(JobStepDispatchIdentity? identity)
    {
        if (State.Status is JobStepStatus.CompletedSuccessfully or JobStepStatus.Removing ||
            identity is not { } dispatch || State.ExecutionStamp != dispatch.Execution)
        {
            return false;
        }
        var read = await DispatchJournal().ReadStep(JobId, dispatch.Execution, JobStepId);
        read.RethrowError();
        return read.AsT0 is { Outcome: null, PreviousOutcome: JobStepDispatchOutcome.NotLaunched or JobStepDispatchOutcome.Failed } record &&
            record.Attempt == dispatch.Attempt;
    }

    async Task<Result<StartJobStepError>> RecordNotLaunched(JobStepDispatchIdentity? identity, StartJobStepError error)
    {
        _ = await WriteDispatchOutcome(identity, JobStepDispatchOutcome.NotLaunched, JobStepResult.Failed(error.ToString()));
        return error;
    }

    async Task<bool> WriteDispatchOutcome(JobStepDispatchIdentity? identity, JobStepDispatchOutcome outcome, JobStepResult result)
    {
        if (identity is not { } dispatch)
        {
            return true;
        }
        if (State.ExecutionStamp != dispatch.Execution)
        {
            return false;
        }
        var options = ServiceProvider.GetService<JsonSerializerOptions>() ?? CratisJsonSerializer.CreateSerializerOptions();
        var store = DispatchJournal();
        var recorded = await store.RecordOutcome(JobId, dispatch.Execution, JobStepId, dispatch.Attempt, outcome, result.SerializeForDispatch(options));
        recorded.RethrowError();
        if (recorded.AsT0)
        {
            return true;
        }
        var read = await store.ReadStep(JobId, dispatch.Execution, JobStepId);
        read.RethrowError();

        // The operation may have committed and then lost its acknowledgement. A different outcome or fence loses.
        return read.AsT0 is { } record && record.Attempt == dispatch.Attempt && record.Outcome == outcome;
    }
}
