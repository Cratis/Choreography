// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBReminderTable;

public class when_upserting_a_reminder : given.a_mongodb_reminder_table
{
    string _firstETag;
    string _secondETag;
    ReminderEntry _read;
    ReminderTableData _all;
    ReminderEntry _missing;

    async Task Because()
    {
        _firstETag = await _table.UpsertRow(Entry(_grain, "watchdog", TimeSpan.FromMinutes(5)));
        _secondETag = await _table.UpsertRow(Entry(_grain, "watchdog", TimeSpan.FromMinutes(7)));
        _read = await _table.ReadRow(_grain, "watchdog");
        _all = await _table.ReadRows(_grain);
        _missing = await _table.ReadRow(_grain, "other");
    }

    [Fact] void should_give_it_a_version() => _firstETag.ShouldNotBeEmpty();
    [Fact] void should_change_the_version_on_every_write() => _secondETag.ShouldNotEqual(_firstETag);
    [Fact] void should_read_back_the_latest_version() => _read.ETag.ShouldEqual(_secondETag);
    [Fact] void should_read_back_the_latest_period() => _read.Period.ShouldEqual(TimeSpan.FromMinutes(7));
    [Fact] void should_read_back_when_it_starts() => _read.StartAt.ShouldEqual(_startAt);
    [Fact] void should_read_back_the_grain() => _read.GrainId.ShouldEqual(_grain);
    [Fact] void should_keep_one_reminder_per_name() => _all.Reminders.Count.ShouldEqual(1);
    [Fact] void should_not_find_a_reminder_that_was_never_written() => _missing.ShouldBeNull();
}
