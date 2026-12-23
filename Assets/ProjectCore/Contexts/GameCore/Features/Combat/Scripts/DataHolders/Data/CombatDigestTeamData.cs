namespace ProjectCore.GameCore
{
    /// <summary>Combat totals of one team, comparable between peers.</summary>
    public readonly struct CombatDigestTeamData
    {
        public CombatDigestTeamData(
            int count,
            int alive,
            int dead,
            int healthSum,
            ulong receivedHitSum,
            ulong confirmedHitSum,
            int invulnerable,
            int hitstun)
        {
            Count = count;
            Alive = alive;
            Dead = dead;
            HealthSum = healthSum;
            ReceivedHitSum = receivedHitSum;
            ConfirmedHitSum = confirmedHitSum;
            Invulnerable = invulnerable;
            Hitstun = hitstun;
        }

        public int Count { get; }
        public int Alive { get; }
        public int Dead { get; }
        public int HealthSum { get; }
        public ulong ReceivedHitSum { get; }
        public ulong ConfirmedHitSum { get; }
        public int Invulnerable { get; }
        public int Hitstun { get; }
    }
}
