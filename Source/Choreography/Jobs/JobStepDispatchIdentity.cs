// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Identifies the job execution and step attempt of a journaled dispatch.
/// </summary>
/// <param name="Execution">The job execution ID.</param>
/// <param name="Attempt">The step attempt number.</param>
[StructLayout(LayoutKind.Auto)]
internal readonly record struct JobStepDispatchIdentity(Guid Execution, int Attempt)
{
    const string ExecutionKey = "Cratis.Choreography.Jobs.DispatchExecution";
    const string AttemptKey = "Cratis.Choreography.Jobs.DispatchAttempt";

    /// <summary>
    /// Reads and clears the dispatch identity from the request context.
    /// </summary>
    /// <returns>The identity, if present.</returns>
    public static JobStepDispatchIdentity? Take()
    {
        var identity = RequestContext.Get(ExecutionKey) is Guid execution && RequestContext.Get(AttemptKey) is int attempt
            ? new JobStepDispatchIdentity(execution, attempt)
            : (JobStepDispatchIdentity?)null;
        Clear();
        return identity;
    }

    /// <summary>
    /// Carries the identity in the request context of an outgoing grain call.
    /// </summary>
    /// <returns>A scope that clears the identity when disposed.</returns>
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

    /// <summary>
    /// Clears the carried dispatch identity at the end of the call.
    /// </summary>
    internal readonly struct Carried : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose() => Clear();
    }
}
