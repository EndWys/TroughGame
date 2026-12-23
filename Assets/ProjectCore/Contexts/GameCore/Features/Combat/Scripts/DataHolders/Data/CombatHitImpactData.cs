namespace ProjectCore.GameCore
{
    /// <summary>Reaction strength of one hit in simulation ticks; authored per attack, carried with its damage.</summary>
    public readonly struct CombatHitImpactData
    {
        public CombatHitImpactData(int hitstunTicks, int hitstopTicks)
        {
            HitstunTicks = hitstunTicks;
            HitstopTicks = hitstopTicks;
        }

        public int HitstunTicks { get; }

        public int HitstopTicks { get; }
    }
}
