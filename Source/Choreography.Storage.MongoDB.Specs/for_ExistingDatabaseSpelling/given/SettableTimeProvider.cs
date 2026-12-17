// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Storage.MongoDB.for_ExistingDatabaseSpelling.given;

public sealed class SettableTimeProvider : TimeProvider
{
    public DateTimeOffset CurrentTime { get; set; } = DateTimeOffset.UnixEpoch;

    public override DateTimeOffset GetUtcNow() => CurrentTime;
}
