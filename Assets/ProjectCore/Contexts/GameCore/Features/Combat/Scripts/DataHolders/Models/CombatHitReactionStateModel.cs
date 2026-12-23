using Fusion;

namespace ProjectCore.GameCore
{
    public struct CombatHitReactionStateModel : INetworkStruct
    {
        public TickTimer HitstunTimer;
        public TickTimer ProtectionTimer;
        // Counters only grow and are never reset: peers detect events by their change.
        public uint ReceivedHitId;
        public uint ConfirmedHitId;
    }
}
