// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.Logging;

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Reports use of a default step storage method once per provider type.
/// </summary>
/// <param name="methodName">The name of the interface method to check.</param>
/// <param name="parameterCount">The number of parameters identifying the overload.</param>
/// <param name="warn">The warning to log when the provider uses the default.</param>
internal sealed partial class StepStorageDefaultWarning(string methodName, int parameterCount, Action<ILogger, string> warn)
{
    readonly ConcurrentDictionary<Type, byte> _checked = new();

    /// <summary>
    /// Gets the warning for providers using the default execution-aware count.
    /// </summary>
    public static StepStorageDefaultWarning ExecutionCounts { get; } = new(nameof(IJobStepStorage.CountByStatus), 2, ExecutionCountsNotImplemented);

    /// <summary>
    /// Checks this provider type and logs the warning if it uses the default implementation.
    /// </summary>
    /// <param name="logger">The logger to report the missing override to.</param>
    /// <param name="storage">The provider to check.</param>
    public void WarnIfDefault(ILogger logger, IJobStepStorage storage)
    {
        var type = storage.GetType();
        if (_checked.ContainsKey(type))
        {
            return;
        }

        if (_checked.TryAdd(type, 0) && UsesDefault(type))
        {
            warn(logger, type.FullName ?? type.Name);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Job step storage {StorageType} does not implement CountByStatus(jobId, executionId); counting steps for a specified execution reads every step of the job")]
    static partial void ExecutionCountsNotImplemented(ILogger logger, string storageType);

    bool UsesDefault(Type type)
    {
        var map = type.GetInterfaceMap(typeof(IJobStepStorage));
        var index = Array.FindIndex(map.InterfaceMethods, method => method.Name == methodName && method.GetParameters().Length == parameterCount);
        return index >= 0 && map.TargetMethods[index].DeclaringType == typeof(IJobStepStorage);
    }
}
