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
        if (identity is { } dispatch)
        {
            _ = await WriteDispatchOutcome(dispatch, JobStepDispatchOutcome.NotLaunched, SerializeDispatchResult(JobStepResult.Failed(error.ToString())));
        }
        return error;
    }

    async Task<JobStepResult?> PersistDeliveredDispatchOutcome(JobStepRun run, JobStepDispatchOutcome outcome, JobStepResult result)
    {
        if (run.DispatchIdentity is not { } dispatch)
        {
            return result;
        }

        var payload = SerializeDispatchResult(result);
        var delay = _options.StepDeliveryRetryDelay;
        for (var attempt = 1; IsCurrent(run) && !run.OutcomePersisted; attempt++)
        {
            try
            {
                var recorded = await WriteDispatchOutcome(dispatch, outcome, payload);
                run.JournaledOutcome = recorded switch
                {
                    JobStepDispatchOutcome.ResultTooLarge => JobStepResult.DispatchResultTooLarge(),
                    { } accepted when accepted == outcome => result,
                    _ => null
                };
                return run.JournaledOutcome;
            }
            catch (Exception exception)
            {
                // Until the journal is durable the watchdog has no result to replay. Keep the run alive.
                logger.FailedDeliveringJobStepOutcome(exception, attempt);
            }
            if (!IsCurrent(run) || run.OutcomePersisted)
            {
                break;
            }
            await WaitBeforeRetry(delay);
            delay = NextRetryDelay(delay);
        }
        return null;
    }

    string? SerializeDispatchResult(JobStepResult result) =>
        result.SerializeForDispatch(ServiceProvider.GetService<JsonSerializerOptions>() ?? CratisJsonSerializer.CreateSerializerOptions());

    async Task<JobStepDispatchOutcome?> WriteDispatchOutcome(JobStepDispatchIdentity dispatch, JobStepDispatchOutcome outcome, string? payload)
    {
        if (State.ExecutionStamp != dispatch.Execution)
        {
            return null;
        }
        var store = DispatchJournal();
        var recorded = await store.RecordOutcome(JobId, dispatch.Execution, JobStepId, dispatch.Attempt, outcome, payload);
        recorded.RethrowError();
        if (recorded.AsT0)
        {
            return outcome;
        }
        var read = await store.ReadStep(JobId, dispatch.Execution, JobStepId);
        read.RethrowError();

        // The write may have committed without an acknowledgement, or the store may have rejected the payload.
        return read.AsT0 is { } record && record.Attempt == dispatch.Attempt ? record.Outcome : null;
    }
}
