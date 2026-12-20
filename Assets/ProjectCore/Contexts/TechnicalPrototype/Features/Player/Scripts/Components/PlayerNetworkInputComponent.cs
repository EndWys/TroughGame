using System;
using Fusion;
using ProjectCore.GameCore;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerNetworkInputComponent : BaseNetworkCallbacksBehaviour
    {
        private ILocalInputReader _localInputReader;

        [Inject]
        private void Construct(ILocalInputReader localInputReader)
        {
            _localInputReader = localInputReader ?? throw new ArgumentNullException(nameof(localInputReader));
        }

        public override void OnInput(NetworkRunner runner, NetworkInput input)
        {
            _localInputReader.Capture();

            Vector2 moveDirection = _localInputReader.ReadValue<Vector2>(PlayerInputActionConstants.Move);
            NetworkButtons buttons = default;
            SetButton(ref buttons, PlayerButton.Dodge, PlayerInputActionConstants.Dodge);
            SetButton(ref buttons, PlayerButton.Attack, PlayerInputActionConstants.Attack);
            SetButton(ref buttons, PlayerButton.CycleAttack, PlayerInputActionConstants.CycleAttack);

            input.Set(new PlayerInputData
            {
                MoveDirection = Vector2.ClampMagnitude(moveDirection, 1f),
                Buttons = buttons,
            });
        }

        private void SetButton(ref NetworkButtons buttons, PlayerButton button, string actionName)
        {
            LocalButtonStateData state = _localInputReader.ReadButton(actionName);

            // A tap shorter than one input poll must still reach the simulation.
            buttons.Set(button, state.IsHeld || state.WasPressed);
        }
    }
}
