// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachineReactor.when_handling;

public class an_event_with_entry_recording_enabled : given.a_reactor
{
    static readonly StateMachineKey _key = new("some-store", "tenant-a", "order-1");
    bool _markedInTheCall;
    bool _markedAfterTheCall;

    protected override Type StateMachineType => typeof(OrderProcess);

    void Establish()
    {
        _options.RecordEntries = true;
        GrainFor(_key).Refresh(Arg.Any<StateMachineRefresh>()).Returns(_ =>
        {
            _markedInTheCall = StateMachineDelivery.Matches(StateMachineType, _key);
            return Task.CompletedTask;
        });
    }

    async Task Because()
    {
        await Reactor.Handle(new LineAdded("sku"), EventContexts.For<LineAdded>("tenant-a", "order-1"));
        _markedAfterTheCall = StateMachineDelivery.Matches(StateMachineType, _key);
    }

    [Fact] void should_mark_the_target_of_the_delivery() => _markedInTheCall.ShouldBeTrue();
    [Fact] void should_clear_the_marker_after_delivery() => _markedAfterTheCall.ShouldBeFalse();
}
