// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Storage.Jobs.for_IJobStorage.when_removing_a_terminal_execution;

public class with_a_legacy_provider : given.a_legacy_store
{
    Catch<bool> _result;
    Catch<bool> _fencedResult;

    void Establish() => _original.RemoveTerminal(_id).Returns(Task.FromResult(Catch.Success(true)));

    async Task Because()
    {
        _result = await _legacy.RemoveTerminal(_id, Guid.NewGuid(), DateTimeOffset.UtcNow);
        _fencedResult = await _legacy.RemoveTerminal(_id, Guid.NewGuid(), DateTimeOffset.UtcNow, 1);
    }

    [Fact] void should_report_that_stamped_removal_is_unsupported() => _result.AsT1.ShouldBeOfExactType<NotSupportedException>();
    [Fact] void should_report_that_removal_fenced_by_history_is_unsupported() => _fencedResult.AsT1.ShouldBeOfExactType<NotSupportedException>();
    [Fact] void should_not_delete_a_job_without_checking_its_execution() => _original.DidNotReceive().RemoveTerminal(_id);
}
