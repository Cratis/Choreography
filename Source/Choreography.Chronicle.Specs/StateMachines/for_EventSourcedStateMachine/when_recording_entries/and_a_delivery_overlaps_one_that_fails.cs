// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Chronicle.StateMachines.Orders;
using Cratis.Choreography.Chronicle.StateMachines.Subscriptions;

namespace Cratis.Choreography.Chronicle.StateMachines.for_EventSourcedStateMachine.when_recording_entries;

public class and_a_delivery_overlaps_one_that_fails : given.a_subscription_with_recorded_entries
{
    readonly TaskCompletionSource _running = new();
    readonly InvalidOperationException _failure = new();
    Exception? _overlapError;
    Exception? _ownerError;
    int _retirementsBeforeFailure;

    async Task Establish()
    {
        _model = new(typeof(SubscriptionMachine.Active));
        _journal.OnRunning = () => _running.Task;
        await Activate(byDelivery: true);
    }

    async Task Because()
    {
        var owner = Deliver<LineAdded>(1);
        _overlapError = await Catch.Exception(() => Deliver<OrderEscalated>(2));
        _retirementsBeforeFailure = RetirementRequests();
        _running.SetException(_failure);
        _ownerError = await Catch.Exception(() => owner);
    }

    [Fact] void should_refuse_the_overlapping_delivery() => _overlapError.ShouldBeOfExactType<StateMachineIsAlreadyRefreshing>();
    [Fact] void should_not_retire_the_activation_for_the_overlap() => _retirementsBeforeFailure.ShouldEqual(0);
    [Fact] void should_fail_the_delivery_that_was_running() => ReferenceEquals(_failure, _ownerError).ShouldBeTrue();
    [Fact] void should_leave_the_failed_delivery_unfinished() => _storage.Recorded!.DeliveryFinished.ShouldBeFalse();
}
