using System;
using Shared;

namespace ProjectCore.GameCore
{
    public sealed class BufferedCommandTransitionProcessor<TStateType, TStatePayload> :
        IMovementStateProcessor<TStateType, TStatePayload>
        where TStateType : struct, Enum
        where TStatePayload : struct
    {
        private readonly IInputBufferController _inputBufferController;
        private readonly ushort _commandId;
        private readonly TStateType _targetState;

        public BufferedCommandTransitionProcessor(
            IInputBufferController inputBufferController,
            ushort commandId,
            TStateType targetState)
        {
            _inputBufferController = inputBufferController ??
                throw new ArgumentNullException(nameof(inputBufferController));
            _commandId = commandId;
            _targetState = targetState;
        }

        public bool Execute(
            TStatePayload payload,
            out TStateType resultState)
        {
            if (!_inputBufferController.HasBufferedCommand(_commandId))
            {
                resultState = default;
                return false;
            }

            resultState = _targetState;
            return true;
        }
    }
}
