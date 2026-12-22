// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

public record Subscription(Type State, bool PauseOnRunning = false);
