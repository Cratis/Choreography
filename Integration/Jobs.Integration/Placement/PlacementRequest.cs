// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.Integration.Placement;

[GenerateSerializer]
public sealed record PlacementRequest([property: Id(0)] int Steps) : IJobRequest;
