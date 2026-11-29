// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Monads;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Serialization.Serializers;

namespace Cratis.Choreography.Serialization.for_OneOfSerializer.when_selecting_a_codec;

public class for_monads : given.a_configured_orleans_serializer
{
    static readonly Type[] _monadTypes =
    [
        typeof(Result<int>),
        typeof(Result<string, int>),
        typeof(Option<int>),
        typeof(Cratis.Monads.Catch),
        typeof(Catch<int>),
        typeof(Catch<int, string>)
    ];

    [Fact]
    public void should_select_the_one_of_codec() =>
        Assert.All(_monadTypes, type =>
            _provider.GetRequiredService<IFieldCodecProvider>().GetCodec(type).ShouldBeOfExactType<OneOfSerializer>());

    [Fact]
    public void should_not_fall_back_to_json() =>
        Assert.All(_monadTypes, type =>
            _provider.GetRequiredService<CratisJsonSerializer>().IsSupportedType(type).ShouldBeFalse());
}
