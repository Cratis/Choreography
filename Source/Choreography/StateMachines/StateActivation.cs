// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.StateMachines;

/// <summary>
/// Specifies which actions run when a state machine installs its resolved state.
/// </summary>
public enum StateActivation
{
    /// <summary>
    /// Run the running actions without repeating the entry actions.
    /// </summary>
    Resume = 0,

    /// <summary>
    /// Run the entry actions before the running actions.
    /// </summary>
    Enter = 1,

    /// <summary>
    /// Defer both entry and running actions until the entry can be completed.
    /// </summary>
    Await = 2
}
