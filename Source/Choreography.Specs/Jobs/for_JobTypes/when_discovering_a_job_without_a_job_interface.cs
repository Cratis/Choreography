// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.for_JobTypes;

[Collection("JobTypes")]
public class when_discovering_a_job_without_a_job_interface : Specification
{
    ITypes _types;
    Exception _result;

    void Establish()
    {
        _types = Substitute.For<ITypes>();
        _types.FindMultiple<IJob>().Returns([typeof(JobWithoutInterface)]);
    }

    void Because() => _result = Catch.Exception(() => _ = new JobTypes(_types));

    [Fact] void should_throw_the_named_exception() => _result.ShouldBeOfExactType<JobClassHasNoUniqueJobInterface>();
    [Fact] void should_name_the_job_class() => ((JobClassHasNoUniqueJobInterface)_result).JobClrType.ShouldEqual(typeof(JobWithoutInterface));
    [Fact] void should_name_the_class_in_the_message() => _result.Message.ShouldContain(nameof(JobWithoutInterface));

    [JobType("without-interface")]
    public class JobWithoutInterface;
}
