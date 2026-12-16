using Shared;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerEntityStateChangedPayload : HandlerPayload
    {
        public PlayerEntityStateChangedPayload(
            IColleague sender,
            PlayerEntityState currentEntityState,
            PlayerEntityState previousEntityState)
        {
            Sender = sender;
            CurrentEntityState = currentEntityState;
            PreviousEntityState = previousEntityState;
        }

        public PlayerEntityState CurrentEntityState { get; }
        public PlayerEntityState PreviousEntityState { get; }
    }
}
