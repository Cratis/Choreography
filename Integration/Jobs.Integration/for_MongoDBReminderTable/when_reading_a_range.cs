// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Cratis.Choreography.Jobs.Integration.for_MongoDBReminderTable;

public class when_reading_a_range : given.a_mongodb_reminder_table
{
    uint _hash;
    int _beginExclusive;
    int _endInclusive;
    int _wrappedAround;
    int _outside;

    async Task Because()
    {
        await _table.UpsertRow(Entry(_grain, "watchdog"));
        _hash = _grain.GetUniformHashCode();

        // (begin, end]: the hash itself is excluded as the beginning and included as the end.
        _beginExclusive = (await _table.ReadRows(_hash, _hash + 100)).Reminders.Count;
        _endInclusive = (await _table.ReadRows(_hash - 100, _hash)).Reminders.Count;

        // When begin is not below end the range wraps past the top of the hash space - and begin == end is the whole ring.
        _wrappedAround = (await _table.ReadRows(_hash - 1, _hash - 2)).Reminders.Count;
        _outside = (await _table.ReadRows(_hash + 1, _hash + 100)).Reminders.Count;
    }

    [Fact] void should_exclude_the_beginning() => _beginExclusive.ShouldEqual(0);
    [Fact] void should_include_the_end() => _endInclusive.ShouldEqual(1);
    [Fact] void should_wrap_around_the_ring() => _wrappedAround.ShouldEqual(1);
    [Fact] void should_not_return_what_is_outside() => _outside.ShouldEqual(0);
}
