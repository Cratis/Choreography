// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Cratis.Choreography.Jobs;
using Cratis.Monads;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Storage.Jobs.for_IJobStepStorage.given;

public class legacy_step_storage(IJobStepStorage inner) : IJobStepStorage
{
    public Task<Catch> RemoveAllForJob(JobId jobId) => inner.RemoveAllForJob(jobId);

    public Task<Catch> RemoveAllNonFailedForJob(JobId jobId) => inner.RemoveAllNonFailedForJob(jobId);

    public Task<Catch> Remove(JobId jobId, JobStepId jobStepId) => inner.Remove(jobId, jobStepId);

    public Task<Catch<IImmutableList<JobStepState>>> GetForJob(JobId jobId, params JobStepStatus[] statuses) => inner.GetForJob(jobId, statuses);

    public Task<Catch<int>> CountForJob(JobId jobId, params JobStepStatus[] statuses) => inner.CountForJob(jobId, statuses);

    public Catch<IObservable<IEnumerable<JobStepState>>> ObserveForJob(JobId jobId) => inner.ObserveForJob(jobId);

    public Task<Catch<TJobStepState, JobStepError>> Read<TJobStepState>(JobId jobId, JobStepId jobStepId) => inner.Read<TJobStepState>(jobId, jobStepId);

    public Task<Catch<OneOf.Types.None, JobStepError>> Save<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState state) => inner.Save(jobId, jobStepId, state);

    public Task<Catch<OneOf.Types.None, JobStepError>> MoveToFailed<TJobStepState>(JobId jobId, JobStepId jobStepId, TJobStepState jobStepState) => inner.MoveToFailed(jobId, jobStepId, jobStepState);
}
