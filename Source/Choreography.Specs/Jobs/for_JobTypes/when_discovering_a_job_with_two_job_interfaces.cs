// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_JobTypes;

[Collection("JobTypes")]
public class when_discovering_a_job_with_two_job_interfaces : Specification
{
    ITypes _types;
    Exception _result;

    void Establish()
    {
        _types = Substitute.For<ITypes>();
        _types.FindMultiple<IJob>().Returns([typeof(JobWithTwoInterfaces)]);
    }

    void Because() => _result = Catch.Exception(() => _ = new JobTypes(_types));

    [Fact] void should_throw_the_named_exception() => _result.ShouldBeOfExactType<JobClassHasNoUniqueJobInterface>();
    [Fact] void should_name_the_job_class() => _result.Message.ShouldContain(nameof(JobWithTwoInterfaces));
    [Fact] void should_name_the_competing_interfaces() => _result.Message.ShouldContain(nameof(IOtherJob));

    [JobType("two-interfaces")]
    public class JobWithTwoInterfaces : NullJobWithSomeRequest, IOtherJob;

    public interface IOtherJob : IJob<SomeJobRequest>;
}
