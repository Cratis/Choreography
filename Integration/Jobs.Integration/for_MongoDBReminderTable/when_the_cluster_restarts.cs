// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBReminderTable;

public class when_the_cluster_restarts : given.a_mongodb_reminder_table
{
    ReminderEntry _afterRestart;
    int _otherServiceCount;

    async Task Because()
    {
        await _table.UpsertRow(Entry(_grain, "watchdog", TimeSpan.FromMinutes(5)));

        var restarted = await CreateTable("service-a");
        _afterRestart = await restarted.ReadRow(_grain, "watchdog");

        var otherService = await CreateTable("service-b");
        _otherServiceCount = (await otherService.ReadRows(_grain)).Reminders.Count;
    }

    [Fact] void should_still_have_the_reminder() => _afterRestart.ShouldNotBeNull();
    [Fact] void should_keep_its_period() => _afterRestart.Period.ShouldEqual(TimeSpan.FromMinutes(5));
    [Fact] void should_not_show_it_to_another_service() => _otherServiceCount.ShouldEqual(0);
}
