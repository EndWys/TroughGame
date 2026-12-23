using Fusion;

namespace ProjectCore.GameCore
{
    public struct CombatHitReactionStateModel : INetworkStruct
    {
        public TickTimer HitstunTimer;
        public TickTimer ProtectionTimer;
        // Durations of the latest applied hitstun and hitstops: they differ per attack, so peers cannot take them from a config.
        public int HitstunTicks;
        public int ReceivedHitstopTicks;
        public int ConfirmedHitstopTicks;
        // Tick of the latest received hit: peers see all hits of one tick as a single change.
        public int ReceivedHitTick;
        // Counters only grow and are never reset: peers detect events by their change.
        public uint ReceivedHitId;
        public uint ConfirmedHitId;
    }
}
