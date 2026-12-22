// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

public class SubscriptionJournal
{
    public List<string> Actions { get; } = [];

    public List<string?> EntryKeys { get; } = [];

    public Func<Task> OnEntry { get; set; } = () => Task.CompletedTask;

    public Func<Task> OnRunning { get; set; } = () => Task.CompletedTask;

    public int ModelChanges { get; set; }
}
