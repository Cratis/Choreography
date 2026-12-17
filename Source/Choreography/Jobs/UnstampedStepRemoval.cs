// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Removes the pre-upgrade steps captured before a terminal job row was deleted.
/// </summary>
/// <remarks>
/// The default <see cref="IJobStepStorage.RemoveUnstampedForJob(JobId, IReadOnlyCollection{JobStepId})"/> deletes
/// nothing. A custom provider that implements only the older overload therefore stops removing pre-upgrade steps, so
/// that is reported once per provider type.
/// </remarks>
internal static partial class UnstampedStepRemoval
{
    static readonly ConcurrentDictionary<Type, bool> _checked = new();

    /// <summary>
    /// Removes the captured steps that are still unstamped.
    /// </summary>
    /// <param name="logger">The logger to report a provider without the conditional removal to.</param>
    /// <param name="storage">The step storage.</param>
    /// <param name="jobId">The job the steps belong to.</param>
    /// <param name="stepIds">The step IDs captured before the job ID was released.</param>
    /// <returns>The result of the removal.</returns>
    public static Task<Catch> Remove(ILogger logger, IJobStepStorage storage, JobId jobId, IReadOnlyCollection<JobStepId> stepIds)
    {
        var type = storage.GetType();
        if (!_checked.ContainsKey(type) && _checked.TryAdd(type, true) && UsesDefault(type))
        {
            ConditionalRemovalNotImplemented(logger, type.FullName ?? type.Name);
        }

        return storage.RemoveUnstampedForJob(jobId, stepIds);
    }

    static bool UsesDefault(Type type)
    {
        var map = type.GetInterfaceMap(typeof(IJobStepStorage));
        var index = Array.FindIndex(map.InterfaceMethods, method =>
            method.Name == nameof(IJobStepStorage.RemoveUnstampedForJob) && method.GetParameters().Length == 2);
        return index >= 0 && map.TargetMethods[index].DeclaringType == typeof(IJobStepStorage);
    }

    [LoggerMessage(LogLevel.Warning, "Job step storage {StorageType} does not implement RemoveUnstampedForJob(jobId, stepIds); steps of jobs from before the upgrade are no longer removed when a finished job is cleared")]
    static partial void ConditionalRemovalNotImplemented(ILogger logger, string storageType);
}
