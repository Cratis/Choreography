// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_UnstampedStepRemoval.given;

/// <summary>
/// A step storage that implements only the members every provider must, so specs can choose which defaults to keep.
/// </summary>
public abstract class StepStorageBase : IJobStepStorage
{
    public List<string> Calls { get; } = [];

    public Task<Catch> RemoveAllForJob(JobId jobId) => throw new NotSupportedException();
    public Task<Catch> RemoveAllNonFailedForJob(JobId jobId) => throw new NotSupportedException();
    public Task<Catch> Remove(JobId jobId, JobStepId jobStepId) => throw new NotSupportedException();
    public virtual Task<Catch<IImmutableList<JobStepState>>> GetForJob(JobId jobId, params JobStepStatus[] statuses) => throw new NotSupportedException();
    public Task<Catch<int>> CountForJob(JobId jobId, params JobStepStatus[] statuses) => throw new NotSupportedException();
    public Catch<IObservable<IEnumerable<JobStepState>>> ObserveForJob(JobId jobId) => throw new NotSupportedException();
    public Task<Catch<TJobStepState, Storage.Jobs.JobStepError>> Read<TJobStepState>(JobId jobId, JobStepId jobStepId) => throw new NotSupportedException();
    public Task<Catch<OneOf.Types.None, Storage.Jobs.JobStepError>> Save<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState state) => throw new NotSupportedException();
    public Task<Catch<OneOf.Types.None, Storage.Jobs.JobStepError>> MoveToFailed<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState jobStepState) => throw new NotSupportedException();
}
