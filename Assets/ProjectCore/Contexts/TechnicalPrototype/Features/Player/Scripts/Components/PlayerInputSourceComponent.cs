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
        private PlayerInputFrameData _currentInput;
        private bool _hasInput;

        [Inject]
        private void Construct(IInputBufferController inputBufferController)
        {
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

            if (input is { DodgePressed: true, MoveDirection: { sqrMagnitude: > 0f } })
            {
                _inputBufferController.BufferCommand(
                    new(MovementInputCommandConstants.DodgeCommandId),
                    MovementInputCommandConstants.DodgeInputBufferLifetimeSeconds);
            }

            _currentInput = new(Vector2.ClampMagnitude(input.MoveDirection, 1f));
            _hasInput = true;
        }
    }
}
