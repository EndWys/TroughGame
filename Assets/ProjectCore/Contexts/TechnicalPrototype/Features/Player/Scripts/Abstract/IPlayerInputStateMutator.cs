using Fusion;

namespace ProjectCore.TechnicalPrototype
{
    public interface IPlayerInputStateMutator : IPlayerInputStateAccessor
    {
        void SetPreviousButtons(NetworkButtons buttons);

        void SetLatestAim(PlayerAimStateModel aim);

        void SetLatestLookAim(PlayerAimStateModel aim);
    }
}
