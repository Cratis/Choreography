// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.Logging;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_UnstampedStepRemoval.when_removing;

public class with_a_provider_that_implements_only_the_older_removal : Specification
{
    ILogger _logger;
    OlderProvider _storage;

    int Warnings => _logger.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(ILogger.Log) && call.GetArguments()[0] is LogLevel.Warning);

    void Establish()
    {
        _logger = Substitute.For<ILogger>();
        _logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        _storage = new OlderProvider();
    }

    async Task Because()
    {
        await UnstampedStepRemoval.Remove(_logger, _storage, JobId.New(), [JobStepId.New()]);
        await UnstampedStepRemoval.Remove(_logger, _storage, JobId.New(), [JobStepId.New()]);
    }

    [Fact] void should_warn_once() => Warnings.ShouldEqual(1);

    sealed class OlderProvider : given.StepStorageBase, IJobStepStorage
    {
        public Task<Catch> RemoveUnstampedForJob(JobId jobId)
        {
            Calls.Add(nameof(RemoveUnstampedForJob));
            return Task.FromResult(Catch.Success());
        }
    }
}
