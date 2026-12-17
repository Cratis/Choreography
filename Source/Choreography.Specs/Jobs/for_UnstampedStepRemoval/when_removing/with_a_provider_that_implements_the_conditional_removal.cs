// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Storage.Jobs;
using Microsoft.Extensions.Logging;
using Catch = Cratis.Monads.Catch;

namespace Cratis.Choreography.Jobs.for_UnstampedStepRemoval.when_removing;

public class with_a_provider_that_implements_the_conditional_removal : Specification
{
    ILogger _logger;
    ConditionalProvider _storage;
    JobStepId _step;

    int Warnings => _logger.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(ILogger.Log) && call.GetArguments()[0] is LogLevel.Warning);

    void Establish()
    {
        _logger = Substitute.For<ILogger>();
        _logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        _storage = new ConditionalProvider();
        _step = JobStepId.New();
    }

    Task Because() => UnstampedStepRemoval.Remove(_logger, _storage, JobId.New(), [_step]);

    [Fact] void should_not_warn() => Warnings.ShouldEqual(0);
    [Fact] void should_remove_the_captured_steps() => _storage.Removed.ShouldContainOnly(_step);

    sealed class ConditionalProvider : given.StepStorageBase, IJobStepStorage
    {
        public List<JobStepId> Removed { get; } = [];

        public Task<Catch> RemoveUnstampedForJob(JobId jobId, IReadOnlyCollection<JobStepId> stepIds)
        {
            Removed.AddRange(stepIds);
            return Task.FromResult(Catch.Success());
        }
    }
}
