// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Carries the durable execution ID to step preparation without changing grain method signatures.
/// </summary>
internal static class JobExecutionStamp
{
    const string Key = "Cratis.Choreography.Jobs.ExecutionStamp";

    /// <summary>
    /// Reads the stamp for this preparation without passing it on to user code or calls.
    /// </summary>
    /// <returns>The stamp, or null for unstamped calls from an older silo.</returns>
    public static Guid? Take()
    {
        var stamp = RequestContext.Get(Key) as Guid?;
        RequestContext.Remove(Key);
        return stamp;
    }

    /// <summary>
    /// Carries the stamp with calls issued by the current flow.
    /// </summary>
    /// <param name="stamp">The owning job's stored execution ID.</param>
    /// <returns>A scope that clears the stamp.</returns>
    public static Carried Carry(Guid? stamp)
    {
        if (stamp is { } id)
        {
            RequestContext.Set(Key, id);
        }
        else
        {
            RequestContext.Remove(Key);
        }
        return default;
    }

    /// <summary>
    /// Clears the execution stamp from the current flow when disposed.
    /// </summary>
    internal readonly struct Carried : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose() => RequestContext.Remove(Key);
    }
}
