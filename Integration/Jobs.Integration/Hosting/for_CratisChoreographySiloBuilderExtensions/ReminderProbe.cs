// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using System.Collections.Concurrent;

namespace Cratis.Choreography.Jobs.Integration.Hosting.for_CratisChoreographySiloBuilderExtensions;

public class ReminderProbe : Grain, IReminderProbe, IRemindable
{
    const string Name = "probe";
    static readonly ConcurrentDictionary<Guid, int> _ticks = new();

    public async Task Register() => await this.RegisterOrUpdateReminder(Name, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));

    public Task<int> Ticks() => Task.FromResult(_ticks.GetValueOrDefault(this.GetPrimaryKey()));

    public Task ReceiveReminder(string reminderName, TickStatus status)
    {
        _ticks.AddOrUpdate(this.GetPrimaryKey(), 1, (_, count) => count + 1);
        return Task.CompletedTask;
    }
}
