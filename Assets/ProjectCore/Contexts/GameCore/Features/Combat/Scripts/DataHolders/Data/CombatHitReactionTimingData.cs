namespace ProjectCore.GameCore
{
    public readonly struct CombatHitReactionTimingData
    {
        public CombatHitReactionTimingData(int hitstunTicks, int protectionTicks)
        {
            HitstunTicks = hitstunTicks;
            ProtectionTicks = protectionTicks;
        }

        public int HitstunTicks { get; }
        public int ProtectionTicks { get; }
    }
}
