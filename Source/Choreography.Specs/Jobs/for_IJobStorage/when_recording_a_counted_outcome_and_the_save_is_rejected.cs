// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Reactive.Subjects;
using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using OneOf.Types;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_IJobStorage;

public class when_recording_a_counted_outcome_and_the_save_is_rejected : Specification
{
    IJobStorage _storage;
    Catch<bool> _result;

    void Establish() => _storage = new RejectingStorage();

    async Task Because() => _result = await _storage.RecordCountedOutcome(JobId.New(), JobStepId.New(), new JobState());

    [Fact] void should_not_acknowledge_the_outcome() => _result.TryGetException(out _).ShouldBeTrue();

    class RejectingStorage : IJobStorage
    {
        public Task<Catch<None, Storage.Jobs.JobError>> Save<TJobState>(JobId jobId, TJobState state) =>
            Task.FromResult<Catch<None, Storage.Jobs.JobError>>(Storage.Jobs.JobError.NotFound);

        public Task<Catch<JobState, Storage.Jobs.JobError>> GetJob(JobId jobId) => throw new NotSupportedException();
        public Task<Catch<IImmutableList<JobState>>> GetJobs(params JobStatus[] statuses) => throw new NotSupportedException();
        public Task<Catch<IImmutableList<JobState>>> GetJobs(JobQuery query) => throw new NotSupportedException();
        public Catch<ISubject<IEnumerable<JobState>>> ObserveJobs(params JobStatus[] statuses) => throw new NotSupportedException();
        public Task<Catch> Remove(JobId jobId) => throw new NotSupportedException();
        public Task<Catch<bool>> RemoveTerminal(JobId jobId) => throw new NotSupportedException();
        public Task<Catch<TJobState, Storage.Jobs.JobError>> Read<TJobState>(JobId jobId) => throw new NotSupportedException();
        public Task<Catch<IImmutableList<TJobState>, Storage.Jobs.JobError>> GetJobs<TJobType, TJobState>(params JobStatus[] statuses) => throw new NotSupportedException();
    }
}
