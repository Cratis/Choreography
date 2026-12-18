// Copyright (c) Cratis. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

using Cratis.Choreography.Actions;

namespace Cratis.Choreography.StateMachines.for_StateMachine.when_activating;

public class and_an_entry_action_cancels_activation : given.a_state_machine
{
    Action? _cancelActivation;
    CancellationToken _activationToken;
    CancellationToken _receivedToken;
    bool _secondActionRan;

    protected override Type? InitialState => typeof(StateWithActions);

    protected override IEnumerable<IState<StateMachineStateForTesting>> CreateStates() =>
    [
        new StateWithActions(
        [
            new CodeAction((_, token) =>
            {
                _receivedToken = token;
                _cancelActivation?.Invoke();
                return Task.FromResult(ActionResult.Succeeded());
            }),
            CodeAction.Run(_ => _secondActionRan = true)
        ])
    ];

    void Establish()
    {
        // The test kit activates the grain on creation. Start the activation under test from a fresh state.
        _ = StateMachine;
        _stateStorage.State = new();
        _secondActionRan = false;
    }

    async Task Because()
    {
        using var cancellation = new CancellationTokenSource();
        _activationToken = cancellation.Token;
        _cancelActivation = cancellation.Cancel;
        await Catch.Exception(() => StateMachine.OnActivateAsync(_activationToken));
    }

    [Fact] void should_pass_the_activation_token_to_the_first_action() => _receivedToken.ShouldEqual(_activationToken);
    [Fact] void should_not_run_the_second_action() => _secondActionRan.ShouldBeFalse();
}
