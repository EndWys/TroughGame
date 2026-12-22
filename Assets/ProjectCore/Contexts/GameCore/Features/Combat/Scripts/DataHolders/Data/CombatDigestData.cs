namespace ProjectCore.GameCore
{
    /// <summary>Combat totals of both teams.</summary>
    public readonly struct CombatDigestData
    {
        public CombatDigestData(CombatDigestTeamData players, CombatDigestTeamData enemies)
        {
            Players = players;
            Enemies = enemies;
        }

        public CombatDigestTeamData Players { get; }
        public CombatDigestTeamData Enemies { get; }
    }
}
