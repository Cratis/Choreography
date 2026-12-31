// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBReminderTable;

public class when_removing_a_reminder : given.a_mongodb_reminder_table
{
    bool _removedWithStaleVersion;
    bool _stillThere;
    bool _removedWithCurrentVersion;
    bool _goneAfter;

    async Task Because()
    {
        var stale = await _table.UpsertRow(Entry(_grain, "watchdog"));
        var current = await _table.UpsertRow(Entry(_grain, "watchdog"));
        _removedWithStaleVersion = await _table.RemoveRow(_grain, "watchdog", stale);
        _stillThere = await _table.ReadRow(_grain, "watchdog") is not null;
        _removedWithCurrentVersion = await _table.RemoveRow(_grain, "watchdog", current);
        _goneAfter = await _table.ReadRow(_grain, "watchdog") is null;
    }

    [Fact] void should_refuse_a_version_that_was_replaced() => _removedWithStaleVersion.ShouldBeFalse();
    [Fact] void should_keep_the_reminder_when_refused() => _stillThere.ShouldBeTrue();
    [Fact] void should_remove_it_with_the_current_version() => _removedWithCurrentVersion.ShouldBeTrue();
    [Fact] void should_be_gone_after_removing() => _goneAfter.ShouldBeTrue();
}
