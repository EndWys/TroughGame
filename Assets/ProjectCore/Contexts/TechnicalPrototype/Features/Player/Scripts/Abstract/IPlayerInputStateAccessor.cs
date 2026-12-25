using Fusion;

namespace ProjectCore.TechnicalPrototype
{
    public interface IPlayerInputStateAccessor
    {
        NetworkButtons PreviousButtons { get; }

        /// <summary>Latest attack aim.</summary>
        PlayerAimStateModel LatestAim { get; }

        /// <summary>Latest facing aim; it may come from another device than the attack aim.</summary>
        PlayerAimStateModel LatestLookAim { get; }
    }
}
