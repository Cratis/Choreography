// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using MongoDB.Bson;
using MongoDB.Driver;

namespace Cratis.Choreography.Jobs.Integration.Hosting.for_CratisChoreographySiloBuilderExtensions;

[Collection(JobsClusterCollection.Name)]
public class when_a_grain_registers_a_reminder : Specification
{
    Guid _key;
    int _ticks;
    long _storedRows;

    async Task Because()
    {
        _key = Guid.NewGuid();
        var probe = JobsClusterFixture.Shared.GrainFactory.GetGrain<IReminderProbe>(_key);
        await probe.Register().WaitAsync(TimeSpan.FromSeconds(30));

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline && (_ticks = await probe.Ticks()) < 1)
        {
            await Task.Delay(250);
        }

        _storedRows = await new MongoClient(JobsClusterFixture.ConnectionString)
            .GetDatabase("orleans")
            .GetCollection<BsonDocument>("reminders")
            .CountDocumentsAsync(Builders<BsonDocument>.Filter.Regex("GrainId", new BsonRegularExpression(_key.ToString("N"))));
    }

    [Fact] void should_fire_the_reminder() => _ticks.ShouldBeGreaterThan(0);
    [Fact] void should_keep_the_reminder_in_mongodb() => _storedRows.ShouldEqual(1L);
}
