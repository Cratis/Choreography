// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Jobs;
using Cratis.Monads;

namespace Cratis.Choreography.Serialization.for_OneOfSerializer.when_round_tripping_through_orleans;

public class a_monad_with_an_enum_case : given.a_configured_orleans_serializer
{
    object _result;

    void Because() => _result = RoundTrip<object>(Result<ResumeJobSuccess, ResumeJobError>.Success(ResumeJobSuccess.JobIsNotRunning));

    [Fact] void should_keep_the_monad_type() => _result.ShouldBeOfExactType<Result<ResumeJobSuccess, ResumeJobError>>();
    [Fact] void should_keep_the_enum_value() => ((ResumeJobSuccess)(Result<ResumeJobSuccess, ResumeJobError>)_result).ShouldEqual(ResumeJobSuccess.JobIsNotRunning);
}
