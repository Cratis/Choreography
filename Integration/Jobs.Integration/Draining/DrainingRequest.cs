// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.Integration.Draining;

/// <summary>
/// The request for a <see cref="IDrainingJob"/>.
/// </summary>
[GenerateSerializer]
public sealed record DrainingRequest : IJobRequest;
