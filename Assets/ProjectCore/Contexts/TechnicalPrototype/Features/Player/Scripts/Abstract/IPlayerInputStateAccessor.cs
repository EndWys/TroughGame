using Fusion;

namespace ProjectCore.TechnicalPrototype
{
    public interface IPlayerInputStateAccessor
    {
        NetworkButtons PreviousButtons { get; }

        PlayerAimStateModel LatestAim { get; }
    }
}
