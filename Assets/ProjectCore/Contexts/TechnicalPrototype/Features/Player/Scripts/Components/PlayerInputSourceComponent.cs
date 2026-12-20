using Fusion;
using ProjectCore.GameCore;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerInputSourceComponent :
        BaseEntityInputSourceComponent<PlayerInputFrameData>,
        IPlayerInputAccessor
    {
        private IInputBufferController _inputBufferController;
        private IPlayerInputStateMutator _inputState;
        private PlayerInputFrameData _currentInput;
        private bool _hasInput;

        [Inject]
        private void Construct(
            IInputBufferController inputBufferController,
            IPlayerInputStateMutator inputState)
        {
            _inputState = inputState;
            _inputBufferController = inputBufferController;
        }

        public PlayerInputFrameData Input => _hasInput ? _currentInput : default;

        public override bool TryGetInput(out PlayerInputFrameData input)
        {
            input = _currentInput;
            return _hasInput;
        }

        protected override void OnInitialize()
        {
            _currentInput = default;
            _hasInput = false;
        }

        protected override void OnResetLocalRuntime()
        {
            _currentInput = default;
            _hasInput = false;
        }

        protected override void OnNetworkTick()
        {
            if (!ParentNetworkBehaviour.GetInput(out PlayerInputData input))
            {
                _currentInput = default;
                _hasInput = false;
                return;
            }

            Vector2 direction = Vector2.ClampMagnitude(input.MoveDirection, 1f);
            // Edges are derived by the simulation; a missing input tick keeps the previous buttons.
            NetworkButtons pressed = input.Buttons.GetPressed(_inputState.PreviousButtons);
            _inputState.SetPreviousButtons(input.Buttons);

            if (direction.sqrMagnitude > 0f)
            {
                _inputState.SetLatestInputDirection(direction);
            }

            if (pressed.IsSet(PlayerButton.Attack))
            {
                Buffer(InputCommandConstants.AttackCommandId);
            }

            // Presses of the same tick are indistinguishable, so Dodge deterministically wins.
            if (pressed.IsSet(PlayerButton.Dodge) && direction.sqrMagnitude > 0f)
            {
                Buffer(InputCommandConstants.DodgeCommandId);
            }

            _currentInput = new(direction, pressed.IsSet(PlayerButton.CycleAttack));
            _hasInput = true;
        }

        private void Buffer(ushort commandId)
        {
            _inputBufferController.BufferCommand(new(commandId), InputCommandConstants.BufferLifetimeSeconds);
        }
    }
}
