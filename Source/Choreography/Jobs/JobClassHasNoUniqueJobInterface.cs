// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs;

/// <summary>
/// Exception that gets thrown when a discovered job class does not implement exactly one interface that derives from <see cref="IJob{TRequest}"/>.
/// </summary>
/// <param name="jobClrType">The job class.</param>
/// <param name="jobInterfaces">The matching job interfaces found on the class; empty when there are none.</param>
public class JobClassHasNoUniqueJobInterface(Type jobClrType, IReadOnlyList<Type> jobInterfaces)
    : Exception(
        jobInterfaces.Count == 0
            ? $"Job class {jobClrType} must implement exactly one interface that derives from IJob<TRequest>, but it implements none"
            : $"Job class {jobClrType} must implement exactly one interface that derives from IJob<TRequest>, but it implements {jobInterfaces.Count}: {string.Join(", ", jobInterfaces)}")
{
    /// <summary>
    /// Gets the job class.
    /// </summary>
    public Type JobClrType { get; } = jobClrType;
}
