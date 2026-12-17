// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

internal readonly record struct JobStepDispatchIdentity(Guid Execution, int Attempt)
{
    const string ExecutionKey = "Cratis.Choreography.Jobs.DispatchExecution";
    const string AttemptKey = "Cratis.Choreography.Jobs.DispatchAttempt";

    public static JobStepDispatchIdentity? Take()
    {
        var identity = RequestContext.Get(ExecutionKey) is Guid execution && RequestContext.Get(AttemptKey) is int attempt
            ? new JobStepDispatchIdentity(execution, attempt)
            : (JobStepDispatchIdentity?)null;
        Clear();
        return identity;
    }

    public Carried Carry()
    {
        RequestContext.Set(ExecutionKey, Execution);
        RequestContext.Set(AttemptKey, Attempt);
        return default;
    }

    static void Clear()
    {
        RequestContext.Remove(ExecutionKey);
        RequestContext.Remove(AttemptKey);
    }

    internal readonly struct Carried : IDisposable
    {
        public void Dispose() => Clear();
    }
}
