// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.Integration;

/// <summary>
/// A job that plans one step per item in the request.
/// </summary>
public class IntegrationJob : Job<IntegrationJobRequest, JobState>, IIntegrationJob
{
    /// <summary>
    /// Gets whether the job stays queryable after completing - the engine removes completed jobs by default.
    /// </summary>
    protected override bool KeepAfterCompleted => true;

    /// <inheritdoc/>
    protected override Task OnAllStepsCompleted()
    {
        IntegrationJobStopSignals.Find(JobId)?.Completed.TrySetResult();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override Task OnStopped()
    {
        IntegrationJobStopSignals.Find(JobId)?.Stopped.TrySetResult();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    protected override Task<IImmutableList<JobStepDetails>> PrepareSteps(IntegrationJobRequest request)
    {
        var stepKey = request.UseScopedStepKeys
            ? new JobStepKey(JobId, JobKey.Scope, JobKey.Namespace)
            : new JobStepKey(JobId, Scope: string.Empty, Namespace: string.Empty);
        return Task.FromResult<IImmutableList<JobStepDetails>>(
            request.Items.Select(item => new JobStepDetails(
                Type: typeof(IIntegrationJobStep),
                Id: JobStepId.New(),
                Key: stepKey,
                Request: item,
                ResultType: typeof(string))).ToImmutableList());
    }
}
