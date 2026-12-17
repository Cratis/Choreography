// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Cratis.Monads;
using MongoDB.Driver;

namespace Cratis.Choreography.Storage.MongoDB.Jobs.for_JobStorage;

public class when_a_terminal_delete_loses_its_acknowledgement : given.a_job_storage_that_retries
{
    readonly TimeoutException _failure = new();
    Catch<bool> _removal;

    void Establish() => _collection.DeleteOneAsync(Arg.Any<FilterDefinition<JobState>>(), Arg.Any<CancellationToken>())
        .Returns(Task.FromException<DeleteResult>(_failure), Task.FromResult<DeleteResult>(new DeleteResult.Acknowledged(0)));

    async Task Because() => _removal = await _storage.RemoveTerminal(_firstJob.Id, Guid.NewGuid(), null);

    [Fact] void should_report_the_original_failure() => (_removal.TryGetException(out var error) && ReferenceEquals(error, _failure)).ShouldBeTrue();
    [Fact] void should_only_attempt_the_delete_once() => _collection.Received(1).DeleteOneAsync(Arg.Any<FilterDefinition<JobState>>(), Arg.Any<CancellationToken>());
}
