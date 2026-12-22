// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines;

/// <summary>
/// Thrown when recording state machine entries is enabled but no entry storage provider is registered.
/// </summary>
public class StateMachineEntryStorageIsNotConfigured : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StateMachineEntryStorageIsNotConfigured"/> class.
    /// </summary>
    public StateMachineEntryStorageIsNotConfigured()
        : base($"Recording state machine entries requires a grain storage provider named '{WellKnownGrainStorageProviders.StateMachineEntries}'.")
    {
    }
}
